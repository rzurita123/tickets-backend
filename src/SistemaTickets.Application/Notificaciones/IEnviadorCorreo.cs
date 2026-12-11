namespace SistemaTickets.Application.Notificaciones;

public interface IEnviadorCorreo
{
    Task EnviarAsync(string destino, string asunto, string cuerpo, CancellationToken cancelacion = default);
}
