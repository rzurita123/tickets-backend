using System.Text.RegularExpressions;
using SistemaTickets.Application.Tickets;
using SistemaTickets.Domain.Soluciones;
using SistemaTickets.Domain.Usuarios;

namespace SistemaTickets.Application.Soluciones;

/// Resolución de un ticket cerrado, con lo necesario para compararla.
public record ResolucionHistorica(
    int TicketId, string Titulo, string Descripcion, string Resolucion,
    int? SistemaId, int? SubsistemaId, int? LocalidadId, DateTime? CerradoEn, int? SolucionAplicadaId, int? TipoProblemaId);

/// La descripción es obligatoria; la clasificación, si viene, mejora el orden.
public record ConsultaSoluciones(
    string? Texto, int? SistemaId = null, int? SubsistemaId = null, int? LocalidadId = null, int? Limite = null,
    int? TipoProblemaId = null);

public enum TipoResultado
{
    Catalogo,
    Ticket,
}

public record MotivoCoincidencia(string Texto, int Puntos);

public record ResultadoBusqueda(
    TipoResultado Tipo, string? CodigoSolucion, int? TicketId, int Puntaje,
    IReadOnlyList<MotivoCoincidencia> Motivos, IReadOnlyList<string> Palabras, int Usos, int Parecidos, DateTime? Fecha, int Similitud);

/// Busca soluciones históricas a partir de la descripción de un problema (RF19), con criterios opcionales (RF20).
public partial class ServicioBusquedaSoluciones(IRepositorioSoluciones soluciones, IRepositorioParametros parametros)
{
    public const int LargoMaximoTexto = 1000;
    private const int MaximoResultados = 15;
    private const int MaximoPalabrasQuePuntuan = 5;

    // Fijo: todavía no es uno de los pesos que configura el administrador.
    private const int PesoTipoProblema = 1;

    private sealed record Pesos(int Sistema, int Subsistema, int PalabraClave, int Localidad, int PalabraComun, int MaxResultados);

    private sealed record Texto(string Normalizado, HashSet<string> Raices)
    {
        public bool Hay => Raices.Count > 0;

        /// Una consulta de una o dos palabras no puede exigir dos coincidencias.
        public int MinimoEnComun => Raices.Count <= 2 ? 1 : 2;
    }

    public async Task<IReadOnlyList<ResultadoBusqueda>> BuscarAsync(
        Usuario usuario, ConsultaSoluciones consulta, CancellationToken cancelacion = default)
    {
        if (!usuario.EsOrmen)
        {
            throw new SinPermisoException("La búsqueda de soluciones es para Mesa de ayuda y gestión de ORMEN.");
        }

        var ingresado = (consulta.Texto ?? string.Empty).Trim();
        if (ingresado.Length > LargoMaximoTexto)
        {
            throw new ErrorTicket($"La descripción puede tener hasta {LargoMaximoTexto} caracteres.", "texto");
        }

        var texto = new Texto(TextoBusqueda.Normalizar(ingresado), TextoBusqueda.Raices(ingresado));
        if (!texto.Hay)
        {
            return [];
        }

        var pesos = await PesosAsync(cancelacion);
        var catalogo = await soluciones.ListarAsync(cancelacion);
        var usos = await soluciones.ContarUsosAsync(cancelacion);
        var historicas = await soluciones.ListarResolucionesAsync(cancelacion);

        return Agrupar(DelCatalogo(catalogo, usos, consulta, texto, pesos), DeTickets(historicas, consulta, texto, pesos), historicas)
            .OrderByDescending(r => r.Puntaje)
            .ThenByDescending(r => r.Similitud)
            .ThenBy(r => r.Tipo)
            .ThenByDescending(r => r.Usos)
            .ThenByDescending(r => r.Fecha)
            .Take(Math.Clamp(consulta.Limite ?? pesos.MaxResultados, 1, MaximoResultados))
            .ToList();
    }

    private static IEnumerable<(int Id, ResultadoBusqueda Resultado)> DelCatalogo(
        IEnumerable<Solucion> catalogo, IReadOnlyDictionary<int, int> usos, ConsultaSoluciones consulta, Texto texto, Pesos pesos)
    {
        foreach (var s in catalogo.Where(s => s.Estado == EstadoSolucion.Aprobada))
        {
            var mismoSistema = consulta.SistemaId is not null && s.SistemaId == consulta.SistemaId;
            var mismoSub = mismoSistema && consulta.SubsistemaId is not null && s.SubsistemaId == consulta.SubsistemaId;
            var claves = s.PalabrasClave.Where(p => Contiene(texto, p)).ToList();
            var yaContadas = claves.SelectMany(TextoBusqueda.Raices).ToHashSet();
            var comunes = EnComun(texto, s.Titulo + " " + s.Texto).Where(p => !yaContadas.Contains(TextoBusqueda.Raiz(p))).ToList();

            var relevante = claves.Count > 0 || mismoSub || comunes.Count >= texto.MinimoEnComun || (comunes.Count > 0 && mismoSistema);
            if (!relevante)
            {
                continue;
            }

            var motivos = new List<MotivoCoincidencia>();
            if (mismoSistema)
            {
                motivos.Add(new("Mismo sistema", pesos.Sistema));
            }

            if (mismoSub)
            {
                motivos.Add(new("Mismo subsistema", pesos.Subsistema));
            }

            motivos.AddRange(claves.Select(c => new MotivoCoincidencia($"Palabra clave «{c}»", pesos.PalabraClave)));
            AgregarPalabrasEnComun(motivos, comunes.Count, pesos);

            var puntaje = motivos.Sum(m => m.Puntos);
            if (puntaje > 0)
            {
                yield return (s.Id, new ResultadoBusqueda(
                    TipoResultado.Catalogo, s.Codigo, s.TicketOrigenId, puntaje, motivos, [.. claves, .. comunes],
                    usos.GetValueOrDefault(s.Id), 0, s.RevisadaEn ?? s.CreadaEn,
                    Similitud(texto, $"{s.Titulo} {s.Texto} {string.Join(' ', s.PalabrasClave)}")));
            }
        }
    }

    private static IEnumerable<(ResolucionHistorica Ticket, ResultadoBusqueda Resultado)> DeTickets(
        IEnumerable<ResolucionHistorica> historicas, ConsultaSoluciones consulta, Texto texto, Pesos pesos)
    {
        foreach (var t in historicas)
        {
            var mismoSistema = consulta.SistemaId is not null && t.SistemaId == consulta.SistemaId;
            var mismoSub = mismoSistema && consulta.SubsistemaId is not null && t.SubsistemaId == consulta.SubsistemaId;
            var mismaLocalidad = consulta.LocalidadId is not null && t.LocalidadId == consulta.LocalidadId;
            var mismoTipo = consulta.TipoProblemaId is not null && t.TipoProblemaId == consulta.TipoProblemaId;
            var comparado = $"{t.Titulo} {t.Descripcion} {t.Resolucion}";
            var comunes = EnComun(texto, comparado);

            var relevante = comunes.Count >= texto.MinimoEnComun || (comunes.Count > 0 && (mismoSistema || mismaLocalidad || mismoTipo));
            if (!relevante)
            {
                continue;
            }

            var motivos = new List<MotivoCoincidencia>();
            if (mismoSistema)
            {
                motivos.Add(new("Mismo sistema", pesos.Sistema));
            }

            if (mismoSub)
            {
                motivos.Add(new("Mismo subsistema", pesos.Subsistema));
            }

            if (mismaLocalidad)
            {
                motivos.Add(new("Misma localidad", pesos.Localidad));
            }

            if (mismoTipo)
            {
                motivos.Add(new("Mismo tipo de problema", PesoTipoProblema));
            }

            AgregarPalabrasEnComun(motivos, comunes.Count, pesos);

            var puntaje = motivos.Sum(m => m.Puntos);
            if (puntaje > 0)
            {
                yield return (t, new ResultadoBusqueda(
                    TipoResultado.Ticket, null, t.TicketId, puntaje, motivos, comunes, 0, 0, t.CerradoEn, Similitud(texto, comparado)));
            }
        }
    }

    /// Cada solución aparece una sola vez, aunque se haya reutilizado en varios tickets.
    private static IEnumerable<ResultadoBusqueda> Agrupar(
        IEnumerable<(int Id, ResultadoBusqueda Resultado)> catalogo,
        IEnumerable<(ResolucionHistorica Ticket, ResultadoBusqueda Resultado)> tickets,
        IReadOnlyList<ResolucionHistorica> historicas)
    {
        var delCatalogo = catalogo.ToDictionary(c => c.Id, c => c.Resultado);
        var sueltos = new List<(string Clave, ResultadoBusqueda Resultado)>();
        foreach (var (ticket, resultado) in tickets.OrderByDescending(t => t.Resultado.Puntaje).ThenByDescending(t => t.Resultado.Fecha))
        {
            if (ticket.SolucionAplicadaId is int id && delCatalogo.TryGetValue(id, out var solucion))
            {
                // Queda la del catálogo, sin perder posición si el ticket coincidía mejor.
                var mejora = resultado.Puntaje > solucion.Puntaje;
                delCatalogo[id] = solucion with
                {
                    Puntaje = mejora ? resultado.Puntaje : solucion.Puntaje,
                    Motivos = mejora ? resultado.Motivos : solucion.Motivos,
                    Similitud = Math.Max(solucion.Similitud, resultado.Similitud),
                    TicketId = solucion.TicketId ?? resultado.TicketId,
                };

                continue;
            }

            var clave = ticket.SolucionAplicadaId is int aplicada
                ? $"catalogo:{aplicada}"
                : $"texto:{TextoBusqueda.Normalizar(SoloResolucion(ticket.Resolucion))}";
            sueltos.Add((clave, resultado));
        }

        // Sin ticket de origen ni uno parecido, se muestra el último que la aplicó.
        foreach (var (id, solucion) in delCatalogo.Where(c => c.Value.TicketId is null).ToList())
        {
            var ultimo = historicas.Where(t => t.SolucionAplicadaId == id).OrderByDescending(t => t.CerradoEn).FirstOrDefault();
            delCatalogo[id] = solucion with { TicketId = ultimo?.TicketId };
        }

        // Del grupo queda el de más puntaje y, a igualdad, el más reciente.
        return delCatalogo.Values.Concat(sueltos
            .GroupBy(s => s.Clave, s => s.Resultado)
            .Select(g => g.OrderByDescending(r => r.Puntaje).ThenByDescending(r => r.Fecha).First() with { Parecidos = g.Count() - 1 }));
    }

    /// Al registrar un ticket ya resuelto, la resolución queda en la descripción, después de "Resolución:".
    private static string SoloResolucion(string texto)
    {
        var ultima = MarcaResolucion().Split(texto)[^1];
        return string.IsNullOrWhiteSpace(ultima) ? texto : ultima;
    }

    [GeneratedRegex(@"^Resolución:[ \t\r]*$", RegexOptions.Multiline)]
    private static partial Regex MarcaResolucion();

    private static void AgregarPalabrasEnComun(List<MotivoCoincidencia> motivos, int cantidad, Pesos pesos)
    {
        if (cantidad > 0)
        {
            motivos.Add(new(
                cantidad == 1 ? "1 palabra en común" : $"{cantidad} palabras en común",
                Math.Min(cantidad, MaximoPalabrasQuePuntuan) * pesos.PalabraComun));
        }
    }

    /// Porcentaje de las palabras de la consulta que aparecen en lo comparado.
    private static int Similitud(Texto texto, string otro)
    {
        var raices = TextoBusqueda.Raices(otro);
        return (int)Math.Round(100.0 * texto.Raices.Count(raices.Contains) / texto.Raices.Count, MidpointRounding.AwayFromZero);
    }

    private static bool Contiene(Texto texto, string palabraClave)
    {
        var raices = TextoBusqueda.Raices(palabraClave);
        return raices.Count > 0
            ? raices.IsSubsetOf(texto.Raices)
            : $" {texto.Normalizado} ".Contains($" {TextoBusqueda.Normalizar(palabraClave)} ", StringComparison.Ordinal);
    }

    private static List<string> EnComun(Texto texto, string otro)
    {
        var vistas = new HashSet<string>();
        return TextoBusqueda.Terminos(otro)
            .Where(p => texto.Raices.Contains(TextoBusqueda.Raiz(p)) && vistas.Add(TextoBusqueda.Raiz(p)))
            .ToList();
    }

    private async Task<Pesos> PesosAsync(CancellationToken cancelacion)
    {
        var valores = (await parametros.ListarAsync(cancelacion)).ToDictionary(p => p.Clave, p => p.Valor);
        return new Pesos(
            valores.GetValueOrDefault("pesoSistema", 3),
            valores.GetValueOrDefault("pesoSubsistema", 2),
            valores.GetValueOrDefault("pesoPalabraClave", 2),
            valores.GetValueOrDefault("pesoLocalidad", 1),
            valores.GetValueOrDefault("pesoPalabraComun", 1),
            valores.GetValueOrDefault("maxResultados", 6));
    }
}
