using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SistemaTickets.Api.Controllers;
using SistemaTickets.Api.TiempoReal;

namespace SistemaTickets.Api.Tests;

/// RF8: el estado actual de cada ticket se ve, y se actualiza, para cualquier tipo de usuario.
public class TiempoRealTests(FabricaApi factory) : IClassFixture<FabricaApi>
{
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task El_detalle_y_el_listado_muestran_el_estado_actual_en_cada_transicion()
    {
        var (cliente, _) = await Sesion("mtechera");
        var (operador, _) = await Sesion("vpereira");

        var id = (await Enviar(cliente, "/api/tickets", Solicitud("Estados"))).Id;
        await VerificarEstado(id, "ABIERTO", cliente, operador);

        await Enviar(operador, $"/api/tickets/{id}/asignar", new SolicitudAsignar("vpereira"));
        await VerificarEstado(id, "EN_PROCESO", cliente, operador);

        await Enviar(operador, $"/api/tickets/{id}/bloquear", new SolicitudBloqueo("Falta repuesto", false));
        await VerificarEstado(id, "BLOQUEADO", cliente, operador);

        await Enviar(operador, $"/api/tickets/{id}/desbloquear", new SolicitudTexto(null));
        await VerificarEstado(id, "EN_PROCESO", cliente, operador);

        await Enviar(operador, $"/api/tickets/{id}/cerrar", new SolicitudCierre("Se cambió el cabezal.", "Resuelto.", null, null, null));
        await VerificarEstado(id, "CERRADO", cliente, operador);

        await Enviar(operador, $"/api/tickets/{id}/reabrir", new SolicitudTexto("Volvió a fallar"));
        await VerificarEstado(id, "EN_PROCESO", cliente, operador);
    }

    [Fact]
    public async Task Un_cambio_de_estado_avisa_a_clientes_y_operadores()
    {
        var (cliente, tokenCliente) = await Sesion("mtechera");
        var (operador, tokenOperador) = await Sesion("vpereira");
        var id = (await Enviar(cliente, "/api/tickets", Solicitud("Aviso"))).Id;

        await using var conexionCliente = Conexion(tokenCliente);
        await using var conexionOperador = Conexion(tokenOperador);
        var avisosCliente = Avisos(conexionCliente);
        var avisosOperador = Avisos(conexionOperador);
        await conexionCliente.StartAsync();
        await conexionOperador.StartAsync();

        await Enviar(operador, $"/api/tickets/{id}/asignar", new SolicitudAsignar("vpereira"));

        using var limite = new CancellationTokenSource(Espera);
        await avisosCliente.ReadAsync(limite.Token);
        await avisosOperador.ReadAsync(limite.Token);
    }

    [Fact]
    public async Task Aprobar_una_solucion_avisa_al_operador()
    {
        var (operador, tokenOperador) = await Sesion("vpereira");
        var (admin, _) = await Sesion("scabrera");
        var alta = await operador.PostAsJsonAsync("/api/soluciones",
            new SolicitudSolucion("Aviso en vivo", "Reiniciar la terminal.", "sis-caja", null, ["aviso"], null));
        var propuesta = (await alta.Content.ReadFromJsonAsync<SolucionDto>())!;

        await using var conexion = Conexion(tokenOperador);
        var canal = Channel.CreateUnbounded<bool>();
        conexion.On(TicketsHub.SolucionesCambiaron, () => { canal.Writer.TryWrite(true); });
        await conexion.StartAsync();

        var aprobada = await admin.PostAsync($"/api/soluciones/{propuesta.Codigo}/aprobar", null);
        Assert.Equal(HttpStatusCode.OK, aprobada.StatusCode);

        using var limite = new CancellationTokenSource(Espera);
        await canal.Reader.ReadAsync(limite.Token);
    }

    [Fact]
    public async Task Una_operacion_rechazada_no_avisa()
    {
        var (cliente, tokenCliente) = await Sesion("mtechera");
        var id = (await Enviar(cliente, "/api/tickets", Solicitud("Sin permiso"))).Id;

        await using var conexion = Conexion(tokenCliente);
        var avisos = Avisos(conexion);
        await conexion.StartAsync();

        var respuesta = await cliente.PostAsJsonAsync($"/api/tickets/{id}/asignar", new SolicitudAsignar("vpereira"));
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);

        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await avisos.ReadAsync(limite.Token));
    }

    [Fact]
    public async Task Sin_token_no_se_puede_conectar()
    {
        await using var conexion = Conexion(null);

        await Assert.ThrowsAsync<HttpRequestException>(() => conexion.StartAsync());
    }

    private static SolicitudTicket Solicitud(string titulo) =>
        new(titulo, "No imprime los comprobantes.", null, "sis-caja", "sub-caja-cierre", "cri-alta", null,
            null, null, false, false, null, null, null);

    private static async Task VerificarEstado(int id, string estado, params HttpClient[] usuarios)
    {
        foreach (var usuario in usuarios)
        {
            var detalle = await usuario.GetFromJsonAsync<TicketDto>($"/api/tickets/{id}");
            Assert.Equal(estado, detalle!.Estado);

            var listado = await usuario.GetFromJsonAsync<PaginaDto<TicketResumenDto>>(
                $"/api/tickets/listado?estado={estado}&porPagina=100");
            Assert.Contains(listado!.Items, t => t.Id == id && t.Estado == estado);
        }
    }

    private static async Task<TicketDto> Enviar<T>(HttpClient cliente, string ruta, T cuerpo)
    {
        var respuesta = await cliente.PostAsJsonAsync(ruta, cuerpo);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<TicketDto>())!;
    }

    private HubConnection Conexion(string? token) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, TicketsHub.Ruta), o =>
            {
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult(token);
            })
            .Build();

    private static ChannelReader<bool> Avisos(HubConnection conexion)
    {
        var canal = Channel.CreateUnbounded<bool>();
        conexion.On(TicketsHub.TicketsCambiaron, () => { canal.Writer.TryWrite(true); });
        return canal.Reader;
    }

    private async Task<(HttpClient Cliente, string Token)> Sesion(string usuario)
    {
        var cliente = factory.CreateClient();
        var contrasena = factory.Services.GetRequiredService<IConfiguration>()["UsuariosIniciales:Contrasena"];
        var respuesta = await cliente.PostAsJsonAsync("/api/auth/ingresar", new SolicitudIngreso(usuario, contrasena));
        var ingreso = await respuesta.Content.ReadFromJsonAsync<RespuestaIngreso>();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ingreso!.Token);
        return (cliente, ingreso.Token);
    }
}
