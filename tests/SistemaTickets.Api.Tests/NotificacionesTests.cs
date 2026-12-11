using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SistemaTickets.Api.Controllers;
using SistemaTickets.Application.Notificaciones;
using SistemaTickets.Domain.Notificaciones;

namespace SistemaTickets.Api.Tests;

public class NotificacionesTests(FabricaApi factory) : IClassFixture<FabricaApi>
{
    [Fact]
    public async Task Una_respuesta_publica_de_ORMEN_avisa_al_creador()
    {
        var cliente = await factory.ClienteConSesion("mtechera");
        var operador = await factory.ClienteConSesion("vpereira");
        var ticket = await cliente.CrearTicket("Con respuesta");

        await operador.PostAsJsonAsync($"/api/tickets/{ticket.Id}/comentarios", new SolicitudComentario("Ya lo estamos viendo.", false, null)).Ok<TicketDto>();
        await operador.PostAsJsonAsync($"/api/tickets/{ticket.Id}/comentarios", new SolicitudComentario("Nota interna.", true, null)).Ok<TicketDto>();
        var correos = await cliente.GetAsync("/api/notificaciones").Ok<List<NotificacionDto>>();

        var correo = Assert.Single(correos, c => c.TicketId == ticket.Id && c.Asunto.EndsWith("nueva respuesta de Mesa de ayuda"));
        Assert.Equal($"Ticket #{ticket.Numero}: nueva respuesta de Mesa de ayuda", correo.Asunto);
        Assert.Contains("\"Ya lo estamos viendo.\"", correo.Cuerpo);
        Assert.StartsWith("Hola Marcelo:", correo.Cuerpo);
        Assert.Equal("mtechera", correo.Para);
        Assert.Equal("CORREO", correo.Canal);
    }

    [Fact]
    public async Task Cada_cliente_ve_solo_sus_correos()
    {
        var pando = await factory.ClienteConSesion("mtechera");
        var lagomar = await factory.ClienteConSesion("lgomez");
        var operador = await factory.ClienteConSesion("vpereira");
        var ticket = await pando.CrearTicket("Sólo para Pando");
        await operador.PostAsJsonAsync($"/api/tickets/{ticket.Id}/asignar", new SolicitudAsignar("vpereira")).Ok<TicketDto>();

        var dePando = await pando.GetAsync("/api/notificaciones").Ok<List<NotificacionDto>>();
        var deLagomar = await lagomar.GetAsync("/api/notificaciones").Ok<List<NotificacionDto>>();
        var deOrmen = await operador.GetAsync("/api/notificaciones").Ok<List<NotificacionDto>>();

        Assert.Contains(dePando, c => c.TicketId == ticket.Id && c.Asunto.EndsWith("Mesa de ayuda lo está atendiendo"));
        Assert.DoesNotContain(deLagomar, c => c.TicketId == ticket.Id);
        Assert.Contains(deOrmen, c => c.TicketId == ticket.Id);
    }

    [Fact]
    public async Task El_cierre_avisa_con_el_mensaje_publico()
    {
        var cliente = await factory.ClienteConSesion("mtechera");
        var operador = await factory.ClienteConSesion("nacosta");
        var ticket = await cliente.CrearTicket("Para cerrar");
        await operador.PostAsJsonAsync($"/api/tickets/{ticket.Id}/asignar", new SolicitudAsignar("nacosta")).Ok<TicketDto>();

        await operador.PostAsJsonAsync($"/api/tickets/{ticket.Id}/cerrar",
            new SolicitudCierre("Interno.", "Quedó resuelto.", null, null, null)).Ok<TicketDto>();
        var correos = await cliente.GetAsync("/api/notificaciones").Ok<List<NotificacionDto>>();

        var cierre = Assert.Single(correos, c => c.TicketId == ticket.Id && c.Asunto == $"Ticket #{ticket.Numero} cerrado");
        Assert.Contains("\"Quedó resuelto.\"", cierre.Cuerpo);
        Assert.DoesNotContain("Interno.", cierre.Cuerpo);
    }

    [Fact]
    public async Task Un_ticket_nuevo_avisa_al_cliente_y_a_Mesa_de_ayuda()
    {
        var cliente = await factory.ClienteConSesion("mtechera");
        var admin = await factory.ClienteConSesion("scabrera");
        var ticket = await cliente.CrearTicket("Recién creado");

        var correos = (await admin.GetAsync("/api/notificaciones").Ok<List<NotificacionDto>>()).Where(c => c.TicketId == ticket.Id).ToList();

        var confirmacion = Assert.Single(correos, c => c.Para == "mtechera");
        Assert.Equal($"Ticket #{ticket.Numero} registrado", confirmacion.Asunto);
        Assert.Contains($"Registramos tu ticket #{ticket.Numero} \"Recién creado\".", confirmacion.Cuerpo);
        Assert.EndsWith("Mesa de ayuda ORMEN", confirmacion.Cuerpo);
        var aMesa = correos.Where(c => c.Asunto == $"Nuevo ticket #{ticket.Numero}: Recién creado").ToList();
        Assert.Equal(["nacosta", "vpereira"], aMesa.Select(c => c.Para).Order());
        Assert.All(aMesa, c => Assert.Contains("Localidad: Ciudad de Pando", c.Cuerpo));
    }

    [Fact]
    public async Task Quien_registra_un_ticket_no_recibe_su_propio_aviso()
    {
        var operador = await factory.ClienteConSesion("vpereira");
        var ticket = await operador.CrearTicket("Registrado por ORMEN", 7);

        var correos = (await operador.GetAsync("/api/notificaciones").Ok<List<NotificacionDto>>()).Where(c => c.TicketId == ticket.Id).ToList();

        var aviso = Assert.Single(correos);
        Assert.Equal("nacosta", aviso.Para);
        Assert.StartsWith("Hola Nicolás:", aviso.Cuerpo);
        Assert.Contains("Valeria Pereira registró el ticket", aviso.Cuerpo);
    }

    [Fact]
    public async Task Devolver_a_la_cola_avisa_al_cliente_el_cambio_de_estado()
    {
        var cliente = await factory.ClienteConSesion("mtechera");
        var operador = await factory.ClienteConSesion("vpereira");
        var ticket = await cliente.CrearTicket("Vuelve a la cola");
        await operador.PostAsJsonAsync($"/api/tickets/{ticket.Id}/asignar", new SolicitudAsignar("vpereira")).Ok<TicketDto>();

        await operador.PostAsync($"/api/tickets/{ticket.Id}/liberar", null).Ok<TicketDto>();
        var correos = await cliente.GetAsync("/api/notificaciones").Ok<List<NotificacionDto>>();

        var aviso = Assert.Single(correos, c => c.TicketId == ticket.Id && c.Asunto == $"Ticket #{ticket.Numero}: el estado cambió a Abierto");
        Assert.Contains("Volvió a la cola de Mesa de ayuda", aviso.Cuerpo);
    }

    [Fact]
    public async Task Un_comentario_del_cliente_avisa_a_quien_atiende_el_ticket()
    {
        var cliente = await factory.ClienteConSesion("mtechera");
        var operador = await factory.ClienteConSesion("nacosta");
        var ticket = await cliente.CrearTicket("Con comentario del cliente");
        await operador.PostAsJsonAsync($"/api/tickets/{ticket.Id}/asignar", new SolicitudAsignar("nacosta")).Ok<TicketDto>();

        await cliente.PostAsJsonAsync($"/api/tickets/{ticket.Id}/comentarios", new SolicitudComentario("Sigue sin imprimir.", false, null)).Ok<TicketDto>();
        var correos = await operador.GetAsync("/api/notificaciones").Ok<List<NotificacionDto>>();

        var aviso = Assert.Single(correos, c => c.TicketId == ticket.Id && c.Asunto.Contains("nuevo comentario"));
        Assert.Equal("nacosta", aviso.Para);
        Assert.Equal($"Ticket #{ticket.Numero}: nuevo comentario de Marcelo Techera", aviso.Asunto);
        Assert.Contains("\"Sigue sin imprimir.\"", aviso.Cuerpo);
    }

    [Fact]
    public async Task Sin_responsable_el_comentario_del_cliente_avisa_a_Mesa_de_ayuda()
    {
        var cliente = await factory.ClienteConSesion("mtechera");
        var operador = await factory.ClienteConSesion("vpereira");
        var ticket = await cliente.CrearTicket("Sin asignar con comentario");

        await cliente.PostAsJsonAsync($"/api/tickets/{ticket.Id}/comentarios", new SolicitudComentario("¿Alguna novedad?", false, null)).Ok<TicketDto>();
        var correos = await operador.GetAsync("/api/notificaciones").Ok<List<NotificacionDto>>();

        var avisos = correos.Where(c => c.TicketId == ticket.Id && c.Asunto.Contains("nuevo comentario")).ToList();
        Assert.Equal(["nacosta", "vpereira"], avisos.Select(c => c.Para).Order());
    }

    [Fact]
    public async Task Los_correos_pendientes_traen_el_numero_y_se_marcan_como_enviados()
    {
        var cliente = await factory.ClienteConSesion("mtechera");
        var ticket = await cliente.CrearTicket("Pendiente de envío");

        await using (var ambito = factory.Services.CreateAsyncScope())
        {
            var notificaciones = ambito.ServiceProvider.GetRequiredService<INotificaciones>();
            var pendiente = Assert.Single(await notificaciones.PendientesAsync(DateTime.MinValue, 500),
                p => p.Notificacion.TicketId == ticket.Id && p.Notificacion.Asunto.EndsWith("registrado"));
            Assert.Equal(ticket.Numero, pendiente.NumeroTicket);
            Assert.True(pendiente.ParaCliente);
            var delTicket = (await notificaciones.PendientesAsync(DateTime.MinValue, 500)).Where(p => p.Notificacion.TicketId == ticket.Id).ToList();
            Assert.Equal(3, delTicket.Count);
            Assert.All(delTicket, p => Assert.Equal(!p.Notificacion.Asunto.StartsWith("Nuevo ticket"), p.ParaCliente));
            pendiente.Notificacion.Estado = EstadoNotificacion.Enviada;
            await notificaciones.GuardarAsync();
        }

        var correos = await cliente.GetAsync("/api/notificaciones").Ok<List<NotificacionDto>>();
        Assert.Equal("ENVIADA", Assert.Single(correos, c => c.TicketId == ticket.Id && c.Asunto.EndsWith("registrado")).Estado);
    }
}
