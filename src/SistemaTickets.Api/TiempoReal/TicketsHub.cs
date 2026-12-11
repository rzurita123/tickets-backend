using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace SistemaTickets.Api.TiempoReal;

/// Canal por el que la Api avisa que cambiaron los tickets (RF8) o las soluciones.
/// El aviso no lleva datos: cada usuario vuelve a consultar la Api, que aplica sus permisos.
[Authorize]
public class TicketsHub : Hub
{
    public const string Ruta = "/hubs/tickets";
    public const string TicketsCambiaron = "ticketsCambiaron";
    public const string SolucionesCambiaron = "solucionesCambiaron";
}
