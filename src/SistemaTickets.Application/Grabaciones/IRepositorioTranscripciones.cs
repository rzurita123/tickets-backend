using SistemaTickets.Domain.Grabaciones;

namespace SistemaTickets.Application.Grabaciones;

public interface IRepositorioTranscripciones
{
    Task<TranscripcionGuardada?> BuscarAsync(string origen, string id, CancellationToken ct);
    Task<TranscripcionGuardada> GuardarAsync(TranscripcionGuardada nueva, CancellationToken ct);
}
