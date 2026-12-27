namespace SistemaTickets.Application.Grabaciones;

public sealed record Grabacion(string Id, DateTime FechaHora, string Interno, string Telefono,
    string? Etiqueta, double DuracionSegundos);

public interface IProveedorGrabaciones
{
    Task<IReadOnlyList<Grabacion>> ObtenerUltimasAsync(int cantidad, CancellationToken cancelacion);
    // El consumidor debe cerrar el flujo recibido.
    Task<Stream?> AbrirAudioAsync(string id, CancellationToken cancelacion);
}
