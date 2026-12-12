using SistemaTickets.Application.Notificaciones;

namespace SistemaTickets.Api.Correo;

public class EnvioDeCorreos(IServiceScopeFactory ambitos, OpcionesCorreo opciones, ILogger<EnvioDeCorreos> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        log.LogInformation("Envío de correos activo desde {Remitente}.", opciones.Remitente);
        using var temporizador = new PeriodicTimer(TimeSpan.FromSeconds(opciones.SegundosEntreEnvios));
        do
        {
            try
            {
                await using var ambito = ambitos.CreateAsyncScope();
                var envio = ambito.ServiceProvider.GetRequiredService<ServicioEnvioCorreos>();
                foreach (var fallo in await envio.EnviarPendientesAsync(stoppingToken))
                {
                    log.LogWarning(fallo.Error, "No se pudo enviar el correo {Id} a {Destino} (intento {Intento}).", fallo.Notificacion.Id, fallo.Destino, fallo.Notificacion.Intentos);
                }
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                log.LogError(error, "Falló el envío de los correos pendientes.");
            }
        }
        while (await temporizador.WaitForNextTickAsync(stoppingToken));
    }
}
