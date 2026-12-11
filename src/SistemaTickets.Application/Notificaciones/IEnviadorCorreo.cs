namespace SistemaTickets.Application.Notificaciones;

public record CorreoSaliente(string Destino, string Asunto, string Texto, string Html);

public interface IEnviadorCorreo
{
    Task EnviarAsync(CorreoSaliente correo, CancellationToken cancelacion = default);
}
