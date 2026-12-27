using Microsoft.AspNetCore.SignalR;
using SistemaTickets.Application.Grabaciones;

namespace SistemaTickets.Api.TiempoReal;

public sealed class AvisosTranscripcion(IHubContext<TicketsHub> hub, ILogger<AvisosTranscripcion> logger)
    : IAvisosTranscripcion
{
    public async Task AvisarAsync()
    {
        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await hub.Clients.Group(TicketsHub.GrupoOrmen).SendAsync(TicketsHub.GrabacionesCambiaron, limite.Token);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo notificar el cambio de estado de la transcripción.");
        }
    }
}
