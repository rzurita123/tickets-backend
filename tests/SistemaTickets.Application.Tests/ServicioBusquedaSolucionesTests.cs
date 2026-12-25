using SistemaTickets.Application.Soluciones;
using SistemaTickets.Application.Tickets;
using SistemaTickets.Domain.Soluciones;
using SistemaTickets.Domain.Usuarios;

namespace SistemaTickets.Application.Tests;

public class ServicioBusquedaSolucionesTests
{
    private static Usuario Persona(Rol rol) => new()
    {
        Id = 1,
        NombreUsuario = "persona",
        Nombre = "Persona",
        Email = "persona@ormen.example",
        HashContrasena = "hash",
        Rol = rol,
    };

    private static Solucion DeCatalogo(string codigo, string titulo, EstadoSolucion estado, params string[] palabras) => new()
    {
        Codigo = codigo,
        Titulo = titulo,
        Texto = "Apagar el equipo y volver a encenderlo.",
        Estado = estado,
        PalabrasClave = [.. palabras],
    };

    private static ResolucionHistorica DeTicket(
        int id, string titulo, string resolucion, int dia = 1, int? sistemaId = null, int? aplicada = null, int? tipo = null) =>
        new(id, titulo, string.Empty, resolucion, sistemaId, null, null, new DateTime(2026, 1, dia, 0, 0, 0, DateTimeKind.Utc), aplicada, tipo);

    private static Task<IReadOnlyList<ResultadoBusqueda>> Buscar(
        ConsultaSoluciones consulta, IReadOnlyList<Solucion>? catalogo = null, IReadOnlyList<ResolucionHistorica>? tickets = null) =>
        new ServicioBusquedaSoluciones(new SolucionesFalsas(catalogo ?? [], tickets ?? []), new ParametrosFalsos())
            .BuscarAsync(Persona(Rol.Operador), consulta);

    [Fact]
    public async Task Una_sola_palabra_alcanza_para_encontrar_una_resolucion()
    {
        var resultados = await Buscar(new("impresora"), tickets: [DeTicket(7, "Impresora trabada", "Cambiar el rollo.")]);

        Assert.Equal(7, Assert.Single(resultados).TicketId);
    }

    [Fact]
    public async Task Encuentra_por_el_texto_de_la_resolucion()
    {
        var resultados = await Buscar(new("reiniciar router"), tickets: [DeTicket(3, "Sin conexión", "Reiniciar el router.")]);

        Assert.Equal(3, Assert.Single(resultados).TicketId);
    }

    [Fact]
    public async Task Encuentra_una_solucion_del_catalogo_por_su_titulo_sin_palabra_clave()
    {
        var resultados = await Buscar(
            new("pantalla congelada"), [DeCatalogo("sol-pantalla", "Pantalla congelada", EstadoSolucion.Aprobada, "tildada")]);

        Assert.Equal("sol-pantalla", Assert.Single(resultados).CodigoSolucion);
    }

    [Fact]
    public async Task Ignora_tildes_mayusculas_y_conjugaciones()
    {
        var resultados = await Buscar(new("NO IMPRIMIÓ"), tickets: [DeTicket(1, "La terminal no imprime", "Cambiar el rollo.")]);

        Assert.Single(resultados);
    }

    [Fact]
    public async Task No_muestra_soluciones_sin_aprobar()
    {
        var resultados = await Buscar(new("impresora"),
        [
            DeCatalogo("sol-pendiente", "Impresora", EstadoSolucion.Pendiente, "impresora"),
            DeCatalogo("sol-rechazada", "Impresora", EstadoSolucion.Rechazada, "impresora"),
        ]);

        Assert.Empty(resultados);
    }

    [Fact]
    public async Task Ordena_primero_lo_mas_parecido()
    {
        var resultados = await Buscar(new("impresora térmica atascada"), tickets:
        [
            DeTicket(1, "Impresora atascada", "Limpiar."),
            DeTicket(2, "Impresora térmica atascada", "Cambiar el cabezal."),
        ]);

        Assert.Equal([2, 1], resultados.Select(r => r.TicketId!.Value));
    }

    [Fact]
    public async Task La_clasificacion_es_opcional_y_mejora_el_orden()
    {
        List<ResolucionHistorica> tickets =
        [
            DeTicket(1, "Impresora", "Limpiar.", dia: 2),
            DeTicket(2, "Impresora", "Cambiar.", dia: 1, sistemaId: 5),
        ];

        var sinSistema = await Buscar(new("impresora"), tickets: tickets);
        var conSistema = await Buscar(new("impresora", SistemaId: 5), tickets: tickets);

        Assert.Equal(1, sinSistema[0].TicketId);
        Assert.Equal(2, conSistema[0].TicketId);
    }

    [Fact]
    public async Task El_tipo_de_problema_mejora_el_orden_sin_descartar_el_resto()
    {
        List<ResolucionHistorica> tickets =
        [
            DeTicket(1, "Impresora", "Limpiar.", dia: 2),
            DeTicket(2, "Impresora", "Cambiar.", dia: 1, tipo: 4),
        ];

        var resultados = await Buscar(new("impresora", TipoProblemaId: 4), tickets: tickets);

        Assert.Equal([2, 1], resultados.Select(r => r.TicketId!.Value));
    }

    [Fact]
    public async Task Agrupa_los_tickets_resueltos_igual()
    {
        var resultados = await Buscar(new("impresora"), tickets:
        [
            DeTicket(1, "Impresora", "Cambiar el rollo.", dia: 1),
            DeTicket(2, "Impresora", "cambiar el ROLLO", dia: 2),
        ]);

        var unico = Assert.Single(resultados);
        Assert.Equal(2, unico.TicketId);
        Assert.Equal(1, unico.Parecidos);
    }

    [Fact]
    public async Task Agrupa_una_resolucion_reutilizada_dentro_de_la_descripcion()
    {
        var resultados = await Buscar(new("impresora"), tickets:
        [
            DeTicket(1, "Impresora", "Cambiar el rollo.", dia: 1),
            DeTicket(2, "Impresora", "La impresora no saca nada.\n\nResolución:\nCambiar el rollo.", dia: 2),
            DeTicket(3, "Impresora", "Sale en blanco.\r\n\r\nResolución:\r\nCambiar el rollo.", dia: 3),
        ]);

        Assert.Equal(2, Assert.Single(resultados).Parecidos);
    }

    [Fact]
    public async Task La_solucion_del_catalogo_reemplaza_a_los_tickets_que_la_usaron()
    {
        var solucion = DeCatalogo("sol-rollo", "Rollo", EstadoSolucion.Aprobada, "impresora");

        var resultados = await Buscar(new("impresora trabada"), [solucion], [DeTicket(1, "Impresora trabada", "Otra cosa.", aplicada: solucion.Id)]);

        var unico = Assert.Single(resultados);
        Assert.Equal("sol-rollo", unico.CodigoSolucion);
        Assert.Equal(1, unico.TicketId);
    }

    [Fact]
    public async Task La_solucion_del_catalogo_informa_su_ticket_de_origen()
    {
        var solucion = DeCatalogo("sol-rollo", "Rollo", EstadoSolucion.Aprobada, "impresora");
        solucion.TicketOrigenId = 8;

        var resultados = await Buscar(new("impresora"), [solucion]);

        Assert.Equal(8, Assert.Single(resultados).TicketId);
    }

    [Fact]
    public async Task Informa_el_porcentaje_de_similitud()
    {
        var resultados = await Buscar(new("impresora térmica atascada"), tickets: [DeTicket(1, "Impresora atascada", "Limpiar.")]);

        Assert.Equal(67, Assert.Single(resultados).Similitud);
    }

    [Fact]
    public async Task A_igual_puntaje_va_primero_lo_mas_similar()
    {
        var resultados = await Buscar(new("impresora atascada", SistemaId: 5), tickets:
        [
            DeTicket(1, "Impresora", "Limpiar.", dia: 2, sistemaId: 5),
            DeTicket(2, "Impresora atascada", "Cambiar.", dia: 1),
        ]);

        Assert.Equal([1, 2], resultados.Select(r => r.TicketId!.Value));
        Assert.Equal([50, 100], resultados.Select(r => r.Similitud));
    }

    [Fact]
    public async Task Sin_descripcion_no_busca_aunque_haya_sistema()
    {
        var resultados = await Buscar(new("", SistemaId: 5), tickets: [DeTicket(1, "Impresora", "Limpiar.", sistemaId: 5)]);

        Assert.Empty(resultados);
    }

    [Fact]
    public async Task Agrupa_los_tickets_de_una_solucion_que_no_coincide_con_la_consulta()
    {
        var resultados = await Buscar(new("impresora"), tickets:
        [
            DeTicket(1, "Impresora", "Primer caso.", aplicada: 9),
            DeTicket(2, "Impresora", "Segundo caso.", aplicada: 9),
        ]);

        Assert.Equal(1, Assert.Single(resultados).Parecidos);
    }

    [Fact]
    public async Task Sin_palabras_significativas_no_hay_resultados()
    {
        var resultados = await Buscar(new("no se de la"), tickets: [DeTicket(1, "Impresora", "Limpiar.")]);

        Assert.Empty(resultados);
    }

    [Fact]
    public async Task Rechaza_una_descripcion_demasiado_larga()
    {
        var texto = new string('a', ServicioBusquedaSoluciones.LargoMaximoTexto + 1);

        var error = await Assert.ThrowsAsync<ErrorTicket>(() => Buscar(new(texto)));

        Assert.Equal("texto", error.Campo);
    }

    [Fact]
    public async Task Un_cliente_no_puede_buscar()
    {
        var servicio = new ServicioBusquedaSoluciones(new SolucionesFalsas([], []), new ParametrosFalsos());

        await Assert.ThrowsAsync<SinPermisoException>(() => servicio.BuscarAsync(Persona(Rol.Cliente), new("impresora")));
    }

    private sealed class SolucionesFalsas(IReadOnlyList<Solucion> catalogo, IReadOnlyList<ResolucionHistorica> tickets) : IRepositorioSoluciones
    {
        public void Eliminar(Solucion solucion) => throw new NotSupportedException();

        public Task<IReadOnlyList<Solucion>> ListarAsync(CancellationToken cancelacion = default) => Task.FromResult(catalogo);

        public Task<IReadOnlyList<ResolucionHistorica>> ListarResolucionesAsync(CancellationToken cancelacion = default) =>
            Task.FromResult(tickets);

        public Task<IReadOnlyDictionary<int, int>> ContarUsosAsync(CancellationToken cancelacion = default) =>
            Task.FromResult<IReadOnlyDictionary<int, int>>(new Dictionary<int, int>());

        public Task<IReadOnlyList<Solucion>> ListarCompletasAsync(EstadoSolucion? estado, CancellationToken cancelacion = default) =>
            throw new NotSupportedException();

        public Task<Solucion?> BuscarAsync(string codigo, CancellationToken cancelacion = default) => throw new NotSupportedException();

        public Task<bool> ExisteCodigoAsync(string codigo, CancellationToken cancelacion = default) => throw new NotSupportedException();

        public Task<bool> TienePropuestaVigenteAsync(int ticketId, CancellationToken cancelacion = default) => throw new NotSupportedException();

        public void Agregar(Solucion solucion) => throw new NotSupportedException();

        public Task GuardarAsync(CancellationToken cancelacion = default) => throw new NotSupportedException();
    }

    private sealed class ParametrosFalsos : IRepositorioParametros
    {
        public Task<IReadOnlyList<ParametroSugerencia>> ListarAsync(CancellationToken cancelacion = default) =>
            Task.FromResult<IReadOnlyList<ParametroSugerencia>>([]);

        public void Agregar(ParametroSugerencia parametro) => throw new NotSupportedException();

        public Task GuardarAsync(CancellationToken cancelacion = default) => throw new NotSupportedException();
    }
}
