using SistemaTickets.Domain.Notificaciones;

namespace SistemaTickets.Application.Notificaciones;

public record FalloEnvio(Notificacion Notificacion, string Destino, Exception Error);

public class ServicioEnvioCorreos(INotificaciones notificaciones, IEnviadorCorreo enviador, OpcionesCorreo opciones, TimeProvider reloj)
{
    private const int Lote = 50;

    private static readonly string[] DestinosSinEntrega =
        [".example", ".test", ".invalid", ".localhost", "@example.com", "@example.org", "@example.net"];

    public async Task<IReadOnlyList<FalloEnvio>> EnviarPendientesAsync(CancellationToken cancelacion = default)
    {
        var desde = reloj.GetUtcNow().UtcDateTime.AddHours(-opciones.HorasAntiguedadMaxima);
        var pendientes = await notificaciones.PendientesAsync(desde, Lote, cancelacion);
        var fallos = new List<FalloEnvio>();
        foreach (var (notificacion, numeroTicket, paraCliente) in pendientes)
        {
            if (SinEntrega(notificacion.Destino))
            {
                notificacion.Estado = EstadoNotificacion.Fallida;
            }
            else
            {
                try
                {
                    await enviador.EnviarAsync(PlantillaCorreo.Armar(notificacion, numeroTicket, opciones.UrlSitio), cancelacion);
                    notificacion.Estado = EstadoNotificacion.Enviada;
                    notificacion.EnviadaEn = reloj.GetUtcNow().UtcDateTime;
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    notificacion.Intentos++;
                    if (notificacion.Intentos >= opciones.MaxIntentos)
                    {
                        notificacion.Estado = EstadoNotificacion.Fallida;
                    }

                    fallos.Add(new FalloEnvio(notificacion, notificacion.Destino, error));
                }
            }

            if (paraCliente && notificacion.Estado != EstadoNotificacion.Pendiente)
            {
                foreach (var copia in Copias(notificacion.Destino))
                {
                    try
                    {
                        await enviador.EnviarAsync(PlantillaCorreo.Armar(notificacion, numeroTicket, opciones.UrlSitio, copia), cancelacion);
                    }
                    catch (Exception error) when (error is not OperationCanceledException)
                    {
                        fallos.Add(new FalloEnvio(notificacion, copia, error));
                    }
                }
            }

            await notificaciones.GuardarAsync(cancelacion);
        }

        return fallos;
    }

    private IEnumerable<string> Copias(string destino) =>
        opciones.Copias
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Where(c => !c.Equals(destino.Trim(), StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase);

    private static bool SinEntrega(string destino) =>
        DestinosSinEntrega.Any(d => destino.Trim().EndsWith(d, StringComparison.OrdinalIgnoreCase));
}
