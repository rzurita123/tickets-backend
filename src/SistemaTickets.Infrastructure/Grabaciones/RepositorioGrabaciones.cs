using Microsoft.EntityFrameworkCore;
using SistemaTickets.Application.Grabaciones;
using SistemaTickets.Domain.Grabaciones;
using SistemaTickets.Infrastructure.Persistencia;

namespace SistemaTickets.Infrastructure.Grabaciones;

public sealed class RepositorioGrabaciones(ContextoTickets db, TimeProvider reloj) : IRepositorioGrabaciones
{
    public async Task<bool> SincronizarAsync(string origen, IReadOnlyList<Grabacion> datos, CancellationToken ct)
    {
        if (datos.Count == 0) return false;
        var ahora = reloj.GetUtcNow().UtcDateTime;
        var ids = datos.Select(g => g.Id).ToArray();
        var existentes = await db.Grabaciones.Where(g => g.Origen == origen && ids.Contains(g.GrabacionId))
            .ToDictionaryAsync(g => g.GrabacionId, ct);

        foreach (var dato in datos.DistinctBy(g => g.Id))
        {
            if (!existentes.TryGetValue(dato.Id, out var fila))
            {
                fila = new GrabacionRegistrada
                {
                    Origen = origen, GrabacionId = dato.Id, Telefono = dato.Telefono, Interno = dato.Interno
                };
                db.Grabaciones.Add(fila);
            }
            else if (fila.FechaHora == dato.FechaHora && fila.Telefono == dato.Telefono &&
                fila.Interno == dato.Interno && fila.Etiqueta == dato.Etiqueta &&
                fila.DuracionSegundos == dato.DuracionSegundos)
            {
                continue;
            }

            fila.FechaHora = dato.FechaHora;
            fila.Telefono = dato.Telefono;
            fila.Interno = dato.Interno;
            fila.Etiqueta = dato.Etiqueta;
            fila.DuracionSegundos = dato.DuracionSegundos;
            fila.ActualizadaUtc = ahora;
        }
        return await db.SaveChangesAsync(ct) > 0;
    }

    public async Task<IReadOnlyList<Grabacion>> UltimasAsync(string origen, int cantidad, CancellationToken ct) =>
        await db.Grabaciones.AsNoTracking().Where(g => g.Origen == origen)
            .OrderByDescending(g => g.FechaHora).ThenByDescending(g => g.GrabacionId.Length)
            .ThenByDescending(g => g.GrabacionId).Take(cantidad)
            .Select(g => new Grabacion(g.GrabacionId, g.FechaHora, g.Interno, g.Telefono,
                g.Etiqueta, g.DuracionSegundos, db.Transcripciones.Any(t =>
                    t.Origen == g.Origen && t.GrabacionId == g.GrabacionId)))
            .ToListAsync(ct);
}
