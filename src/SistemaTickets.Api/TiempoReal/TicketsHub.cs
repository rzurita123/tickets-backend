using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace SistemaTickets.Api.TiempoReal;

/// Canal por el que la Api avisa que cambiaron los tickets (RF8) o las soluciones.
/// El aviso no lleva datos: cada usuario vuelve a consultar la Api, que aplica sus permisos.
[Authorize]
public class TicketsHub : Hub
{
    public const string GrabacionesCambiaron = "grabacionesCambiaron";
    public const string GrupoOrmen = "operadoresOrmen";

    public override async Task OnConnectedAsync()
    {
        if (Context.User?.IsInRole("Operador") == true || Context.User?.IsInRole("Administrador") == true)
            await Groups.AddToGroupAsync(Context.ConnectionId, GrupoOrmen);
        await base.OnConnectedAsync();
    }

    public const string Ruta = "/hubs/tickets";
    public const string TicketsCambiaron = "ticketsCambiaron";
    public const string SolucionesCambiaron = "solucionesCambiaron";
}
