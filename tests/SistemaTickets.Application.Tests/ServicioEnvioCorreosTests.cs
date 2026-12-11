using SistemaTickets.Application.Notificaciones;
using SistemaTickets.Domain.Notificaciones;

namespace SistemaTickets.Application.Tests;

public class ServicioEnvioCorreosTests
{
    private static readonly DateTime Ahora = new(2026, 12, 11, 15, 0, 0, DateTimeKind.Utc);

    private static Notificacion Correo(string destino, int horasAtras = 0) => new()
    {
        Destino = destino,
        Canal = CanalNotificacion.Correo,
        Asunto = "Ticket #1 registrado",
        Cuerpo = "Hola",
        CreadaEn = Ahora.AddHours(-horasAtras),
    };

    private static (ServicioEnvioCorreos Servicio, NotificacionesFalsas Bandeja, EnviadorFalso Enviador) Crear(params Notificacion[] pendientes)
    {
        var bandeja = new NotificacionesFalsas(pendientes);
        var enviador = new EnviadorFalso();
        return (new ServicioEnvioCorreos(bandeja, enviador, new OpcionesCorreo { MaxIntentos = 2, UrlSitio = "https://tickets.example.org/" }, new RelojFijo(Ahora)), bandeja, enviador);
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

    private sealed class NotificacionesFalsas(Notificacion[] todas) : INotificaciones
    {
        public int Guardados { get; private set; }

        public void Encolar(Notificacion notificacion) => throw new NotSupportedException();

        public Task<IReadOnlyList<Notificacion>> ListarAsync(int? destinatarioId, int limite, CancellationToken cancelacion = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<CorreoPendiente>> PendientesAsync(DateTime desde, int limite, CancellationToken cancelacion = default) =>
            Task.FromResult<IReadOnlyList<CorreoPendiente>>(
                todas.Where(n => n.Estado == EstadoNotificacion.Pendiente && n.CreadaEn >= desde).Take(limite).Select(n => new CorreoPendiente(n, 1)).ToList());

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

        public Task EnviarAsync(CorreoSaliente correo, CancellationToken cancelacion = default)
        {
            if (Falla)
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
