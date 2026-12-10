using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.SignalR;

namespace SistemaTickets.Api.TiempoReal;

/// Avisa a los usuarios conectados cuando una operación de escritura termina bien.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public abstract class AvisaCambiosAttribute(string aviso) : Attribute, IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        var ejecutado = await next();
        var http = context.HttpContext;
        if (HttpMethods.IsGet(http.Request.Method) || ejecutado.Exception is not null
            || http.Response.StatusCode is < 200 or >= 300)
        {
            return;
        }

        var hub = http.RequestServices.GetRequiredService<IHubContext<TicketsHub>>();
        await hub.Clients.All.SendAsync(aviso);
    }
}

public sealed class AvisaCambiosDeTicketsAttribute() : AvisaCambiosAttribute(TicketsHub.TicketsCambiaron);

public sealed class AvisaCambiosDeSolucionesAttribute() : AvisaCambiosAttribute(TicketsHub.SolucionesCambiaron);
