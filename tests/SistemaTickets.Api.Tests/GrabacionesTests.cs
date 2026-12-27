using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using NAudio.Wave;
using SistemaTickets.Application.Grabaciones;
using SistemaTickets.Infrastructure.Grabaciones;

namespace SistemaTickets.Api.Tests;

public class GrabacionesTests : IDisposable
{
    private readonly DirectoryInfo carpeta = Directory.CreateTempSubdirectory("tickets-audio-");
    private const string Ruta = "/api/grabaciones";

    private sealed class FabricaLocal(string ruta) : FabricaApi
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(s => s.AddSingleton<IProveedorGrabaciones>(new ProveedorGrabacionesLocal(ruta)));
        }
    }

    private void Crear(int numero)
    {
        var nombre = $"[Logística]_3050-01234567_202612221200{numero:00}({numero}).wav";
        using var wav = new WaveFileWriter(Path.Combine(carpeta.FullName, nombre), new WaveFormat(8000, 16, 1));
        wav.Write(new byte[16000]);
    }

    [Fact]
    public async Task ListaLasQuinceMasRecientesYDetectaAltasAlConsultar()
    {
        using var fabrica = new FabricaLocal(carpeta.FullName);
        using var cliente = await fabrica.ClienteConSesion("vpereira");
        Assert.Empty(await cliente.GetAsync(Ruta).Ok<Grabacion[]>());
        for (int i = 16; i >= 1; i--) Crear(i);
        File.WriteAllBytes(Path.Combine(carpeta.FullName, "[]_3050-123_20261222130000(18).wav"), [1]);
        File.WriteAllBytes(Path.Combine(carpeta.FullName, "otro.wav"), [1]);
        var lista = await cliente.GetAsync(Ruta).Ok<Grabacion[]>();
        Assert.Equal(15, lista.Length);
        Assert.Equal("16", lista[0].Id);
        Assert.Equal("2", lista[^1].Id);
        Assert.Equal("Logística", lista[0].Etiqueta);
        Assert.Equal("01234567", lista[0].Telefono);
        Assert.Equal("3050", lista[0].Interno);
        Assert.Equal(1, lista[0].DuracionSegundos);
        Crear(17);
        var nueva = await cliente.GetAsync(Ruta).Ok<Grabacion[]>();
        Assert.Equal(15, nueva.Length);
        Assert.Equal("17", nueva[0].Id);
        Assert.Equal("3", nueva[^1].Id);
    }

    [Fact]
    public async Task RestringeElAccesoYNotificaCarpetaInexistente()
    {
        using var fabrica = new FabricaLocal(Path.Combine(carpeta.FullName, "inexistente"));
        using var anonimo = fabrica.CreateClient();
        using var externo = await fabrica.ClienteConSesion("mtechera");
        using var operador = await fabrica.ClienteConSesion("vpereira");
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.GetAsync(Ruta)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await externo.GetAsync(Ruta)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await operador.GetAsync(Ruta)).StatusCode);
    }

    public void Dispose() => carpeta.Delete(recursive: true);
}
