using Microsoft.AspNetCore.SignalR;
using SistemaTickets.Api.TiempoReal;
using SistemaTickets.Application.Grabaciones;

namespace SistemaTickets.Api.Configuracion;

public sealed class SincronizadorGrabaciones(IServiceScopeFactory ambitos, IHubContext<TicketsHub> hub,
    ILogger<SincronizadorGrabaciones> logger, IConfiguration configuracion) : BackgroundService
{
    private readonly TimeSpan intervalo = TimeSpan.FromSeconds(
        Math.Clamp(configuracion.GetValue("Grabaciones:IntervaloSegundos", 15), 1, 86400));
    private bool falloInformado;
    private volatile bool disponible;
    public bool Disponible => disponible;

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!configuracion.GetValue("Grabaciones:Sincronizar", true)) return;
        await EjecutarCicloAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var temporizador = new PeriodicTimer(intervalo);
        while (await temporizador.WaitForNextTickAsync(stoppingToken))
            await EjecutarCicloAsync(stoppingToken);
    }

    public async Task EjecutarCicloAsync(CancellationToken ct)
    {
        bool cambios;
        try
        {
            await using var ambito = ambitos.CreateAsyncScope();
            var proveedor = ambito.ServiceProvider.GetRequiredService<IProveedorGrabaciones>();
            var repositorio = ambito.ServiceProvider.GetRequiredService<IRepositorioGrabaciones>();
            var datos = await proveedor.ObtenerMetadatosAsync(ct);
            cambios = await repositorio.SincronizarAsync(proveedor.Origen, datos, ct);
            disponible = true;
            falloInformado = false;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            if (disponible || !falloInformado)
                logger.LogWarning(ex, "No se pudo sincronizar el catálogo de grabaciones. Se conservará el historial.");
            falloInformado = true;
            disponible = false;
            return;
        }

        if (!cambios) return;
        try
        {
            await hub.Clients.Group(TicketsHub.GrupoOrmen).SendAsync(TicketsHub.GrabacionesCambiaron, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Se guardaron las grabaciones pero no se pudo enviar el aviso.");
        }
    }


}
