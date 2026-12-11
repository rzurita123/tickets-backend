using Azure;
using Azure.Communication.Email;
using Azure.Identity;
using SistemaTickets.Application.Notificaciones;

namespace SistemaTickets.Infrastructure.Notificaciones;

public class EnviadorCorreoAzure(OpcionesCorreo opciones) : IEnviadorCorreo
{
    private readonly EmailClient _cliente = string.IsNullOrWhiteSpace(opciones.CadenaConexion)
        ? new EmailClient(new Uri(opciones.Endpoint!), new DefaultAzureCredential())
        : new EmailClient(opciones.CadenaConexion);

    public async Task EnviarAsync(string destino, string asunto, string cuerpo, CancellationToken cancelacion = default)
    {
        var mensaje = new EmailMessage(opciones.Remitente!, destino, new EmailContent(asunto) { PlainText = cuerpo });
        await _cliente.SendAsync(WaitUntil.Started, mensaje, cancelacion);
    }
}
