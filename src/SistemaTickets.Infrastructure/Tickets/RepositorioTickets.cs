using Microsoft.EntityFrameworkCore;
using SistemaTickets.Application.Tickets;
using SistemaTickets.Domain.Tickets;
using SistemaTickets.Domain.Usuarios;
using SistemaTickets.Infrastructure.Persistencia;

namespace SistemaTickets.Infrastructure.Tickets;

public class RepositorioTickets(ContextoTickets contexto) : IRepositorioTickets
{
    private const int PrimerNumero = 1001;

    public async Task<IReadOnlyList<Ticket>> ListarParaAsync(Usuario usuario, bool incluirBorradores, CancellationToken cancelacion = default)
    {
        return await Completos()
            .AsNoTracking()
            .Where(VisibilidadTickets.Para(usuario))
            .Where(t => incluirBorradores || t.Estado != EstadoTicket.Borrador)
            .OrderBy(t => t.Id)
            .ToListAsync(cancelacion);
    }

    public Task<Ticket?> BuscarAsync(int id, CancellationToken cancelacion = default) =>
        Completos().FirstOrDefaultAsync(t => t.Id == id, cancelacion);

    public async Task<int> SiguienteNumeroAsync(CancellationToken cancelacion = default) =>
        (await contexto.Tickets.MaxAsync(t => t.Numero, cancelacion) ?? PrimerNumero - 1) + 1;

    public void Agregar(Ticket ticket) => contexto.Tickets.Add(ticket);

    public void Eliminar(Ticket ticket) => contexto.Tickets.Remove(ticket);

    public async Task GuardarAsync(CancellationToken cancelacion = default)
    {
        var conComentarioNuevo = contexto.ChangeTracker.Entries<Actividad>()
            .Where(a => a.State == EntityState.Added && a.Entity.Tipo == TipoActividad.Comentario)
            .Select(a => a.Entity.TicketId)
            .ToHashSet();

        foreach (var ticket in contexto.ChangeTracker.Entries<Ticket>()
            .Where(t => (t.State is EntityState.Modified or EntityState.Unchanged) && conComentarioNuevo.Contains(t.Entity.Id)))
        {
            // Fuerza el control de concurrencia incluso si la fecha del comentario coincide con la anterior.
            ticket.Property(t => t.ActualizadoEn).IsModified = true;
        }

        try
        {
            await contexto.SaveChangesAsync(cancelacion);
        }
        catch (DbUpdateConcurrencyException e) when (e.Entries.Any(t => t.Entity is Ticket))
        {
            throw new ErrorTicket("El estado del ticket cambió. Actualizá la página antes de volver a intentarlo.");
        }
    }

    private IQueryable<Ticket> Completos() =>
        contexto.Tickets.Include(t => t.Actividades).Include(t => t.Adjuntos).AsSplitQuery();
}
