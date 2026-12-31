namespace SistemaTickets.Application.Grabaciones;

public interface IRepositorioGrabaciones
{
    Task<bool> SincronizarAsync(string origen, IReadOnlyList<Grabacion> datos, CancellationToken ct);
    Task<IReadOnlyList<Grabacion>> UltimasAsync(string origen, int cantidad, CancellationToken ct);
}
