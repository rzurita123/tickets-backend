using Microsoft.EntityFrameworkCore;
using SistemaTickets.Application.Grabaciones;
using SistemaTickets.Domain.Grabaciones;
using SistemaTickets.Infrastructure.Persistencia;

namespace SistemaTickets.Infrastructure.Grabaciones;

public sealed class RepositorioTranscripciones(ContextoTickets db) : IRepositorioTranscripciones
{
    public Task<TranscripcionGuardada?> BuscarAsync(string origen, string id, CancellationToken ct) =>
        db.Transcripciones.AsNoTracking().SingleOrDefaultAsync(t => t.Origen == origen && t.GrabacionId == id, ct);

    public Task<HashSet<string>> IdsGuardadosAsync(string origen, string[] ids, CancellationToken ct) =>
        db.Transcripciones.Where(t => t.Origen == origen && ids.Contains(t.GrabacionId))
            .Select(t => t.GrabacionId).ToHashSetAsync(ct);

    public async Task<TranscripcionGuardada> GuardarAsync(TranscripcionGuardada nueva, CancellationToken ct)
    {
        db.Transcripciones.Add(nueva);
        try
        {
            await db.SaveChangesAsync(ct);
            return nueva;
        }
        catch (DbUpdateException)
        {
            // Si otra instancia insertó la misma clave, devolver la primera versión confirmada.
            db.Entry(nueva).State = EntityState.Detached;
            var existente = await BuscarAsync(nueva.Origen, nueva.GrabacionId, ct);
            if (existente is null) throw;
            return existente;
        }
    }
}
