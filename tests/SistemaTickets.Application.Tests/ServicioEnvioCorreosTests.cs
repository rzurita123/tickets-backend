using SistemaTickets.Application.Notificaciones;
using SistemaTickets.Domain.Notificaciones;

namespace SistemaTickets.Application.Tests;

public class ServicioEnvioCorreosTests
{
    private static readonly DateTime Ahora = new(2026, 12, 11, 15, 0, 0, DateTimeKind.Utc);

    private const int IdOperador = 1;

    private static Notificacion Correo(string destino, int horasAtras = 0, int destinatarioId = 7) => new()
    {
        DestinatarioId = destinatarioId,
        Destino = destino,
        Canal = CanalNotificacion.Correo,
        Asunto = "Ticket #1 registrado",
        Cuerpo = "Hola",
        CreadaEn = Ahora.AddHours(-horasAtras),
    };

    private static (ServicioEnvioCorreos Servicio, NotificacionesFalsas Bandeja, EnviadorFalso Enviador) Crear(params Notificacion[] pendientes) =>
        CrearConCopias([], pendientes);

    private static (ServicioEnvioCorreos Servicio, NotificacionesFalsas Bandeja, EnviadorFalso Enviador) CrearConCopias(string[] copias, params Notificacion[] pendientes)
    {
        var bandeja = new NotificacionesFalsas(pendientes);
        var enviador = new EnviadorFalso();
        return (new ServicioEnvioCorreos(bandeja, enviador, new OpcionesCorreo { MaxIntentos = 2, UrlSitio = "https://tickets.example.org/", Copias = copias }, new RelojFijo(Ahora)), bandeja, enviador);
    }

    [Fact]
    public async Task Envia_los_pendientes_y_los_marca_como_enviados()
    {
        var correo = Correo("cliente@ormen.com.uy");
        var (servicio, bandeja, enviador) = Crear(correo);

        var fallos = await servicio.EnviarPendientesAsync();

        Assert.Empty(fallos);
        Assert.Equal(["cliente@ormen.com.uy"], enviador.Destinos);
        Assert.Contains("https://tickets.example.org/#/tickets/1", enviador.Enviados[0].Html);
        Assert.Equal(EstadoNotificacion.Enviada, correo.Estado);
        Assert.Equal(Ahora, correo.EnviadaEn);
        Assert.True(bandeja.Guardados > 0);
    }

    [Fact]
    public async Task No_envia_a_casillas_de_ejemplo()
    {
        var correo = Correo("vpereira@ormen.example");
        var (servicio, _, enviador) = Crear(correo);

        await servicio.EnviarPendientesAsync();

        Assert.Empty(enviador.Destinos);
        Assert.Equal(EstadoNotificacion.Fallida, correo.Estado);
    }

    [Fact]
    public async Task Reintenta_hasta_el_maximo_y_despues_lo_da_por_fallido()
    {
        var correo = Correo("cliente@ormen.com.uy");
        var (servicio, _, enviador) = Crear(correo);
        enviador.Falla = true;

        var fallos = await servicio.EnviarPendientesAsync();
        Assert.Single(fallos);
        Assert.Equal(EstadoNotificacion.Pendiente, correo.Estado);

        await servicio.EnviarPendientesAsync();
        Assert.Equal(EstadoNotificacion.Fallida, correo.Estado);
        Assert.Equal(2, correo.Intentos);
    }

    [Fact]
    public async Task No_manda_avisos_viejos()
    {
        var viejo = Correo("cliente@ormen.com.uy", horasAtras: 30);
        var (servicio, _, enviador) = Crear(viejo);

        await servicio.EnviarPendientesAsync();

        Assert.Empty(enviador.Destinos);
        Assert.Equal(EstadoNotificacion.Pendiente, viejo.Estado);
    }

    [Fact]
    public async Task Manda_una_copia_a_cada_casilla_de_la_lista()
    {
        var correo = Correo("cliente@ormen.com.uy");
        var (servicio, _, enviador) = CrearConCopias(["emilia@correo.uy", " ALAN@correo.uy ", "alan@correo.uy", "Cliente@ormen.com.uy"], correo);

        await servicio.EnviarPendientesAsync();

        Assert.Equal(["cliente@ormen.com.uy", "emilia@correo.uy", "ALAN@correo.uy"], enviador.Destinos);
        var copia = enviador.Enviados[1];
        Assert.Equal("[Copia] Ticket #1 registrado", copia.Asunto);
        Assert.StartsWith("Copia del aviso enviado a cliente@ormen.com.uy.", copia.Texto);
        Assert.Contains("Copia del aviso enviado a cliente@ormen.com.uy.", copia.Html);
        Assert.DoesNotContain("Copia del aviso", enviador.Enviados[0].Html);
    }

    [Fact]
    public async Task Las_copias_salen_aunque_el_destinatario_sea_de_ejemplo()
    {
        var correo = Correo("vpereira@ormen.example");
        var (servicio, _, enviador) = CrearConCopias(["emilia@correo.uy"], correo);

        await servicio.EnviarPendientesAsync();

        Assert.Equal(["emilia@correo.uy"], enviador.Destinos);
        Assert.Equal(EstadoNotificacion.Fallida, correo.Estado);
    }

    [Fact]
    public async Task Los_avisos_a_ORMEN_no_se_copian()
    {
        var correo = Correo("vpereira@ormen.example", destinatarioId: IdOperador);
        var (servicio, _, enviador) = CrearConCopias(["emilia@correo.uy"], correo);

        await servicio.EnviarPendientesAsync();

        Assert.Empty(enviador.Destinos);
        Assert.Equal(EstadoNotificacion.Fallida, correo.Estado);
    }

    [Fact]
    public async Task Las_copias_esperan_a_que_salga_el_aviso()
    {
        var correo = Correo("cliente@ormen.com.uy");
        var (servicio, _, enviador) = CrearConCopias(["emilia@correo.uy"], correo);
        enviador.Fallan.Add("cliente@ormen.com.uy");

        await servicio.EnviarPendientesAsync();
        Assert.Empty(enviador.Destinos);

        enviador.Fallan.Clear();
        await servicio.EnviarPendientesAsync();
        await servicio.EnviarPendientesAsync();

        Assert.Equal(["cliente@ormen.com.uy", "emilia@correo.uy"], enviador.Destinos);
    }

    [Fact]
    public async Task Una_copia_que_falla_no_cambia_el_aviso()
    {
        var correo = Correo("cliente@ormen.com.uy");
        var (servicio, _, enviador) = CrearConCopias(["emilia@correo.uy"], correo);
        enviador.Fallan.Add("emilia@correo.uy");

        var fallos = await servicio.EnviarPendientesAsync();

        Assert.Equal("emilia@correo.uy", Assert.Single(fallos).Destino);
        Assert.Equal(EstadoNotificacion.Enviada, correo.Estado);
        Assert.Equal(0, correo.Intentos);
    }

    private sealed class NotificacionesFalsas(Notificacion[] todas) : INotificaciones
    {
        public int Guardados { get; private set; }

        public void Encolar(Notificacion notificacion) => throw new NotSupportedException();

        public Task<IReadOnlyList<Notificacion>> ListarAsync(int? destinatarioId, int limite, CancellationToken cancelacion = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<CorreoPendiente>> PendientesAsync(DateTime desde, int limite, CancellationToken cancelacion = default) =>
            Task.FromResult<IReadOnlyList<CorreoPendiente>>(
                todas.Where(n => n.Estado == EstadoNotificacion.Pendiente && n.CreadaEn >= desde).Take(limite).Select(n => new CorreoPendiente(n, 1, n.DestinatarioId != IdOperador)).ToList());

        public Task GuardarAsync(CancellationToken cancelacion = default)
        {
            Guardados++;
            return Task.CompletedTask;
        }
    }

    private sealed class EnviadorFalso : IEnviadorCorreo
    {
        public List<CorreoSaliente> Enviados { get; } = [];

        public IEnumerable<string> Destinos => Enviados.Select(c => c.Destino);

        public bool Falla { get; set; }

        public HashSet<string> Fallan { get; } = [];

        public Task EnviarAsync(CorreoSaliente correo, CancellationToken cancelacion = default)
        {
            if (Falla || Fallan.Contains(correo.Destino))
            {
                throw new InvalidOperationException("Sin servicio");
            }

            Enviados.Add(correo);
            return Task.CompletedTask;
        }
    }

    private sealed class RelojFijo(DateTime ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(ahora);
    }
}
