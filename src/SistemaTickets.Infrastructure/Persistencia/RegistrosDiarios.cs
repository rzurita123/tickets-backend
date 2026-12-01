using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SistemaTickets.Domain.Catalogos;
using SistemaTickets.Domain.Tickets;
using SistemaTickets.Domain.Usuarios;

namespace SistemaTickets.Infrastructure.Persistencia;

internal static class RegistrosDiarios
{
    private const string PrefijoReferencia = "Registro diario de ejemplo #";

    /// Sede del registro original → departamento y localidad.
    private static readonly Dictionary<string, (int Departamento, string Localidad)> Sedes = new()
    {
        ["artigas"] = (2, "Ciudad de Artigas"),
        ["bella-union"] = (2, "Bella Unión"),
        ["canelones"] = (3, "Canelones"),
        ["santa-lucia"] = (5, "Santa Lucía"),
        ["pando"] = (6, "Ciudad de Pando"),
        ["pando-pando"] = (6, "Ciudad de Pando"),
        ["pando-atlantida"] = (6, "Atlántida Agencia"),
        ["pando-sucursal-atlantida"] = (6, "Atlántida Sucursal"),
        ["pando-barros-blancos"] = (6, "Barros Blancos"),
        ["pando-floresta"] = (6, "La Floresta"),
        ["pando-p-carrasco"] = (6, "Paso Carrasco"),
        ["pando-suarez"] = (6, "Joaquín Suárez 11"),
        ["pando-lagomar"] = (6, "Lagomar"),
        ["pando-san-jacinto"] = (6, "San Jacinto"),
        ["pando-sauce"] = (6, "Sauce"),
        ["pando-solymar"] = (6, "Solymar"),
        ["pando-tala"] = (6, "Tala"),
        ["san-ramon"] = (7, "Ciudad de San Ramón"),
        ["rosario"] = (9, "Ciudad de Rosario"),
        ["rosario-colonia"] = (9, "Colonia del Sacramento"),
        ["rosario-florencio-sanchez"] = (9, "Florencio Sánchez"),
        ["rosario-juan-lacaze"] = (9, "Juan Lacaze"),
        ["rosario-valdense"] = (9, "Colonia Valdense"),
        ["carmelo"] = (10, "Ciudad de Carmelo"),
        ["carmelo-ombues"] = (10, "Ombúes de Lavalle"),
        ["durazno"] = (11, "Ciudad de Durazno"),
        ["durazno-carmen"] = (11, "Carmen"),
        ["durazno-sarandi-del-yi"] = (11, "Sarandí del Yi"),
        ["flores"] = (12, "Flores"),
        ["florida"] = (13, "Ciudad de Florida"),
        ["florida-sarandi-grande"] = (13, "Sarandí Grande"),
        ["lavalleja"] = (15, "Banca de Lavalleja"),
        ["batlle"] = (16, "Ciudad de Batlle y Ordóñez"),
        ["batlle-varela"] = (16, "José Pedro Varela"),
        ["paysandu"] = (18, "Ciudad de Paysandú"),
        ["fray-bentos"] = (19, "Ciudad de Fray Bentos"),
        ["young"] = (20, "Young"),
        ["rivera"] = (21, "Ciudad de Rivera"),
        ["rocha"] = (22, "Ciudad de Rocha"),
        ["rocha-5"] = (22, "Rocha 5"),
        ["rocha-agencias-1-y-6"] = (22, "Ciudad de Rocha"),
        ["rocha-chuy"] = (22, "Chuy"),
        ["rocha-la-paloma"] = (22, "La Paloma"),
        ["salto-banca"] = (24, "Banca de Salto"),
        ["salto-agencias"] = (24, "Agencias Agrupadas"),
        ["soriano"] = (26, "Banca de Soriano"),
        ["soriano-dolores"] = (26, "Dolores"),
        ["paso-de-los-toros"] = (28, "Banca de Paso de los Toros"),
        ["paso-de-los-toros-agencia-4"] = (28, "Paso de los Toros Agencia 4"),
        ["paso-de-los-toros-agencia-7"] = (28, "Paso de los Toros Agencia 7"),
        ["treinta-y-tres-cerro-chato"] = (29, "Cerro Chato"),
        ["treinta-y-tres-santa-clara"] = (29, "Santa Clara"),
        ["treinta-y-tres-vergara"] = (29, "Vergara"),
    };

    private sealed record Registro(
        DateTime Fecha, string Localidad, string Sistema, string Subsistema, string Titulo,
        string Descripcion, string Referencia, string? Autor, string Comentario, bool Cerrado);

    public static async Task CargarAsync(ContextoTickets contexto)
    {
        var operadorId = await contexto.Usuarios
            .Where(u => u.Rol == Rol.Operador)
            .OrderByDescending(u => u.NombreUsuario == "vpereira")
            .ThenBy(u => u.Id)
            .Select(u => (int?)u.Id)
            .FirstOrDefaultAsync();
        if (operadorId is null)
        {
            return;
        }

        using var recurso = typeof(RegistrosDiarios).Assembly.GetManifestResourceStream(
            "SistemaTickets.Infrastructure.Persistencia.RegistrosDiarios.json")
            ?? throw new InvalidOperationException("Faltan los registros diarios de ejemplo.");
        var registros = JsonSerializer.Deserialize<Registro[]>(recurso)!;
        var estrategia = contexto.Database.CreateExecutionStrategy();
        var idOperador = operadorId.Value;

        await estrategia.ExecuteAsync(async () =>
        {
            contexto.ChangeTracker.Clear();
            await CargarEnTransaccionAsync(contexto, idOperador, registros);
        });
    }

    private static async Task CargarEnTransaccionAsync(ContextoTickets contexto, int operadorId, Registro[] registros)
    {
        await using var transaccion = contexto.Database.IsRelational()
            ? await contexto.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;

        var existentes = await contexto.Set<Actividad>()
            .Where(a => a.Tipo == TipoActividad.Comentario && a.Privada &&
                a.Texto != null && a.Texto.StartsWith(PrefijoReferencia))
            .Select(a => a.Texto!)
            .ToListAsync();
        var referencias = existentes.Select(texto => texto.Split('\n', 2)[0]).ToHashSet();
        // La posición es la referencia del registro. Agregar nuevos ejemplos al final del JSON.
        var pendientes = registros.Select((registro, indice) => (Registro: registro, Referencia: $"{PrefijoReferencia}{indice + 1:D3}"))
            .Where(p => !referencias.Contains(p.Referencia)).ToArray();
        if (pendientes.Length == 0)
        {
            return;
        }

        var departamentos = await contexto.Departamentos.ToDictionaryAsync(d => d.Numero, d => d.Id);
        var localidades = await contexto.Localidades.ToListAsync();
        Localidad LocalidadDe(Registro registro)
        {
            if (Sedes.TryGetValue(Codigo(registro.Referencia), out var sede)
                && departamentos.TryGetValue(sede.Departamento, out var departamentoId)
                && localidades.FirstOrDefault(l => l.DepartamentoId == departamentoId && l.Nombre == sede.Localidad) is { } conocida)
            {
                return conocida;
            }

            var porNombre = localidades.FirstOrDefault(l => string.Equals(l.Nombre, registro.Localidad, StringComparison.OrdinalIgnoreCase));
            if (porNombre is not null)
            {
                return porNombre;
            }

            var nueva = contexto.Localidades.Add(new Localidad { Nombre = registro.Localidad }).Entity;
            localidades.Add(nueva);
            return nueva;
        }

        var localidadPorReferencia = pendientes.ToDictionary(p => p.Referencia, p => LocalidadDe(p.Registro));
        var sistemas = (await contexto.Sistemas.OrderBy(s => s.Id).ToListAsync())
            .GroupBy(s => s.Nombre, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var nombre in pendientes.Select(p => p.Registro.Sistema).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!sistemas.ContainsKey(nombre))
            {
                sistemas.Add(nombre, contexto.Sistemas.Add(new Sistema { Codigo = "sis-reg-" + Codigo(nombre), Nombre = nombre }).Entity);
            }
        }
        await contexto.SaveChangesAsync();

        var subsistemas = (await contexto.Subsistemas.OrderBy(s => s.Id).ToListAsync())
            .ToLookup(s => s.SistemaId);
        var porSistema = pendientes.Select(p => p.Registro).GroupBy(r => sistemas[r.Sistema].Id);
        var subsistemasPorSistema = new Dictionary<int, Dictionary<string, Subsistema>>();
        foreach (var grupo in porSistema)
        {
            var catalogo = subsistemas[grupo.Key]
                .GroupBy(s => s.Nombre, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            subsistemasPorSistema.Add(grupo.Key, catalogo);
            foreach (var nombre in grupo.Select(r => r.Subsistema).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!catalogo.ContainsKey(nombre))
                {
                    var subsistema = new Subsistema
                    {
                        SistemaId = grupo.Key,
                        Codigo = $"sub-reg-{Codigo(grupo.First().Sistema)}-{Codigo(nombre)}",
                        Nombre = nombre,
                    };
                    catalogo.Add(nombre, contexto.Subsistemas.Add(subsistema).Entity);
                }
            }
        }
        await contexto.SaveChangesAsync();

        var criticidad = await contexto.Criticidades.SingleAsync(c => c.Codigo == "cri-media");
        var tipo = await contexto.TiposProblema.SingleAsync(t => t.Codigo == "tp-nodef");
        var numero = (await contexto.Tickets.MaxAsync(t => t.Numero) ?? 1000) + 1;
        foreach (var (registro, referencia) in pendientes)
        {
            var sistema = sistemas[registro.Sistema];
            var ticket = Ticket.NuevoBorrador(operadorId, registro.Fecha);
            ticket.Titulo = registro.Titulo;
            ticket.Descripcion = $"Sede original: {registro.Referencia}\n\n{registro.Descripcion}";
            ticket.LocalidadId = localidadPorReferencia[referencia].Id;
            ticket.SistemaId = sistema.Id;
            ticket.SubsistemaId = subsistemasPorSistema[sistema.Id][registro.Subsistema].Id;
            ticket.CriticidadId = criticidad.Id;
            ticket.TipoProblemaId = tipo.Id;
            var autor = $"{referencia}\nAutor del registro original: {registro.Autor ?? "Sin identificar"}";

            if (registro.Cerrado)
            {
                ticket.RegistrarResuelto(numero++, true, false, operadorId, registro.Fecha, registro.Comentario, null, []);
                ticket.Comentar(operadorId, registro.Fecha, autor, true);
            }
            else
            {
                ticket.Registrar(numero++, true, false, operadorId, registro.Fecha);
                ticket.Comentar(operadorId, registro.Fecha, $"{autor}\n\n{registro.Comentario}".TrimEnd(), true);
            }

            contexto.Tickets.Add(ticket);
        }
        await contexto.SaveChangesAsync();
        if (transaccion is not null)
        {
            await transaccion.CommitAsync();
        }
    }

    private static string Codigo(string nombre) =>
        string.Join('-', new string(nombre.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ')
            .ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
