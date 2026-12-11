using Microsoft.EntityFrameworkCore;
using SistemaTickets.Application.Notificaciones;
using SistemaTickets.Domain.Notificaciones;
using SistemaTickets.Domain.Usuarios;
using SistemaTickets.Infrastructure.Persistencia;

namespace SistemaTickets.Infrastructure.Notificaciones;

public class NotificacionesEf(ContextoTickets contexto) : INotificaciones
{
    public void Encolar(Notificacion notificacion) => contexto.Notificaciones.Add(notificacion);

    public async Task<IReadOnlyList<Notificacion>> ListarAsync(int? destinatarioId, int limite, CancellationToken cancelacion = default)
    {
        var consulta = contexto.Notificaciones.AsNoTracking();
        if (destinatarioId is int id)
        {
            consulta = consulta.Where(n => n.DestinatarioId == id);
        }

        return await consulta
            .OrderByDescending(n => n.CreadaEn).ThenByDescending(n => n.Id)
            .Take(limite)
            .ToListAsync(cancelacion);
    }

    public async Task<IReadOnlyList<CorreoPendiente>> PendientesAsync(DateTime desde, int limite, CancellationToken cancelacion = default)
    {
        var pendientes = await contexto.Notificaciones
            .Where(n => n.Estado == EstadoNotificacion.Pendiente && n.Canal == CanalNotificacion.Correo && n.CreadaEn >= desde)
            .OrderBy(n => n.CreadaEn).ThenBy(n => n.Id)
            .Take(limite)
            .ToListAsync(cancelacion);
        var ids = pendientes.Where(n => n.TicketId is not null).Select(n => n.TicketId!.Value).Distinct().ToList();
        var numeros = await contexto.Tickets.AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Select(t => new { t.Id, t.Numero })
            .ToDictionaryAsync(t => t.Id, t => t.Numero, cancelacion);
        var destinatarios = pendientes.Where(n => n.DestinatarioId is not null).Select(n => n.DestinatarioId!.Value).Distinct().ToList();
        var clientes = await contexto.Usuarios.AsNoTracking()
            .Where(u => destinatarios.Contains(u.Id) && u.Rol == Rol.Cliente)
            .Select(u => u.Id)
            .ToListAsync(cancelacion);
        return pendientes
            .Select(n => new CorreoPendiente(
                n,
                n.TicketId is int id ? numeros.GetValueOrDefault(id) : null,
                n.DestinatarioId is int d && clientes.Contains(d)))
            .ToList();
    }

    public Task GuardarAsync(CancellationToken cancelacion = default) => contexto.SaveChangesAsync(cancelacion);
}
