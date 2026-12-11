using SistemaTickets.Domain.Notificaciones;
using SistemaTickets.Domain.Tickets;
using SistemaTickets.Domain.Usuarios;

namespace SistemaTickets.Application.Notificaciones;

public enum MotivoAviso
{
    Comentario,
    Estado,
    EnProceso,
    Elevado,
    Bloqueado,
    Cierre,
    Reapertura,
    Registro,
}

public enum AvisoOrmen
{
    NuevoTicket,
    Comentario,
}

/// Correo al creador del ticket cuando ORMEN lo actualiza, sólo con información pública, y a ORMEN cuando entra un ticket o comenta el cliente.
public static class AvisosTicket
{
    public const string LineaDetalle = "Podés ver el detalle ingresando al Sistema de tickets.";

    public static Notificacion? Componer(Ticket ticket, Usuario? creador, Usuario actor, MotivoAviso motivo, string? detalle, DateTime ahora)
    {
        if (ticket.Privado || creador is not { Rol: Rol.Cliente, Activo: true })
        {
            return null;
        }

        var numero = Numero(ticket);
        var estado = NombreEstado(ticket.Estado);
        var asunto = motivo switch
        {
            MotivoAviso.Comentario => $"Ticket {numero}: nueva respuesta de Mesa de ayuda",
            MotivoAviso.Estado => $"Ticket {numero}: el estado cambió a {estado}",
            MotivoAviso.EnProceso => $"Ticket {numero}: Mesa de ayuda lo está atendiendo",
            MotivoAviso.Elevado => $"Ticket {numero}: se derivó a otro nivel de soporte",
            MotivoAviso.Bloqueado => $"Ticket {numero}: en espera de un factor externo",
            MotivoAviso.Cierre => $"Ticket {numero} cerrado",
            MotivoAviso.Reapertura => $"Ticket {numero} reabierto",
            MotivoAviso.Registro => $"Ticket {numero} registrado",
            _ => $"Ticket {numero} actualizado",
        };
        var registro = motivo == MotivoAviso.Registro;
        var resumen = registro
            ? $"Registramos tu ticket {numero} \"{ticket.Titulo}\"."
            : $"Tu ticket {numero} \"{ticket.Titulo}\" tuvo una actualización.";
        var firma = registro ? "Mesa de ayuda ORMEN" : $"Mesa de ayuda ORMEN ({actor.Nombre})";

        return Nueva(ticket, creador, asunto, resumen, detalle, firma, ahora);
    }

    public static Notificacion? ComponerParaOrmen(Ticket ticket, Usuario destinatario, Usuario actor, AvisoOrmen aviso, string? detalle, DateTime ahora)
    {
        if (!destinatario.EsOrmen || !destinatario.Activo || destinatario.Id == actor.Id)
        {
            return null;
        }

        var numero = Numero(ticket);
        var nuevo = aviso == AvisoOrmen.NuevoTicket;
        var asunto = nuevo
            ? $"Nuevo ticket {numero}: {ticket.Titulo}"
            : $"Ticket {numero}: nuevo comentario de {actor.Nombre}";
        var resumen = nuevo
            ? $"{actor.Nombre} registró el ticket {numero} \"{ticket.Titulo}\"."
            : $"{actor.Nombre} comentó en el ticket {numero} \"{ticket.Titulo}\".";

        return Nueva(ticket, destinatario, asunto, resumen, detalle, "Sistema de tickets ORMEN", ahora);
    }

    public static string NombreEstado(EstadoTicket estado) => estado switch
    {
        EstadoTicket.Borrador => "Borrador",
        EstadoTicket.Abierto => "Abierto",
        EstadoTicket.EnProceso => "En curso",
        EstadoTicket.Bloqueado => "Bloqueado",
        EstadoTicket.Cerrado => "Cerrado",
        _ => estado.ToString(),
    };

    private static string Numero(Ticket ticket) => ticket.Numero is int n ? $"#{n}" : string.Empty;

    private static Notificacion Nueva(Ticket ticket, Usuario destinatario, string asunto, string resumen, string? detalle, string firma, DateTime ahora)
    {
        var lineas = new List<string>
        {
            $"Hola {destinatario.Nombre.Split(' ')[0]}:",
            string.Empty,
            resumen,
            $"Estado actual: {NombreEstado(ticket.Estado)}.",
        };
        if (!string.IsNullOrEmpty(detalle))
        {
            lineas.Add(string.Empty);
            lineas.Add(detalle);
        }

        lineas.Add(string.Empty);
        lineas.Add(LineaDetalle);
        lineas.Add(string.Empty);
        lineas.Add(firma);

        return new Notificacion
        {
            TicketId = ticket.Id,
            DestinatarioId = destinatario.Id,
            Destino = destinatario.Email,
            Canal = CanalNotificacion.Correo,
            Asunto = asunto,
            Cuerpo = string.Join('\n', lineas),
            CreadaEn = ahora,
        };
    }
}
