using SistemaTickets.Application.Notificaciones;
using SistemaTickets.Domain.Notificaciones;
using SistemaTickets.Domain.Tickets;
using SistemaTickets.Domain.Usuarios;

namespace SistemaTickets.Application.Tests;

public class PlantillaCorreoTests
{
    private static Notificacion Aviso(string? detalle)
    {
        var ticket = new Ticket { Titulo = "No imprime <tickets>", Descripcion = "x" };
        ticket.Registrar(42, false, false, 7, DateTime.UtcNow);
        var cliente = new Usuario { Id = 7, NombreUsuario = "mtechera", Nombre = "Marcelo Techera", Email = "mtechera@pando.com.uy", HashContrasena = "x", Rol = Rol.Cliente };
        var operador = new Usuario { Id = 1, NombreUsuario = "vpereira", Nombre = "Valeria Pereira", Email = "v@ormen.com.uy", HashContrasena = "x", Rol = Rol.Operador };
        return AvisosTicket.Componer(ticket, cliente, operador, MotivoAviso.Comentario, detalle, DateTime.UtcNow)!;
    }

    [Fact]
    public void Lleva_un_boton_al_ticket_en_el_sitio()
    {
        var correo = PlantillaCorreo.Armar(Aviso(null), 42, "https://tickets.example.org/");

        Assert.Single(correo.Html.Split("href=\"https://tickets.example.org/#/tickets/42\"").Skip(1));
        Assert.Contains("Ver el ticket #42", correo.Html);
        Assert.Contains("src=\"https://tickets.example.org/assets/logo-ormen.png\"", correo.Html);
        Assert.Contains($"{AvisosTicket.LineaDetalle}\nhttps://tickets.example.org/#/tickets/42", correo.Texto);
    }

    [Fact]
    public void Sin_sitio_configurado_no_lleva_enlace()
    {
        var aviso = Aviso(null);
        var correo = PlantillaCorreo.Armar(aviso, 42, null);

        Assert.DoesNotContain("href=", correo.Html);
        Assert.Contains(AvisosTicket.LineaDetalle, correo.Html);
        Assert.Equal(aviso.Cuerpo, correo.Texto);
    }

    [Fact]
    public void Escapa_el_texto_del_ticket_y_de_los_mensajes()
    {
        var correo = PlantillaCorreo.Armar(Aviso("Mensaje de Mesa de ayuda:\n\"<script>alert(1)</script>\""), 42, "https://tickets.example.org");

        Assert.DoesNotContain("<script>", correo.Html);
        Assert.Contains("&lt;script&gt;", correo.Html);
        Assert.Contains("No imprime &lt;tickets&gt;", correo.Html);
        Assert.Contains("Mensaje de Mesa de ayuda:<br>", correo.Html);
    }
}
