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

    public async Task EnviarAsync(CorreoSaliente correo, CancellationToken cancelacion = default)
    {
        var mensaje = new EmailMessage(opciones.Remitente!, correo.Destino, new EmailContent(correo.Asunto) { PlainText = correo.Texto, Html = correo.Html });
        await _cliente.SendAsync(WaitUntil.Started, mensaje, cancelacion);
    }
}
