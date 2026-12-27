namespace SistemaTickets.Application.Grabaciones;

public sealed record Grabacion(string Id, DateTime FechaHora, string Interno, string Telefono,
    string? Etiqueta, double DuracionSegundos);

public interface IProveedorGrabaciones
{
    Task<IReadOnlyList<Grabacion>> ObtenerUltimasAsync(int cantidad, CancellationToken cancelacion);
}
