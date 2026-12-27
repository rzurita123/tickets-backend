using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using SistemaTickets.Api.TiempoReal;
using SistemaTickets.Infrastructure.Persistencia;
using System.Net.Http.Json;
using SistemaTickets.Api.Configuracion;
using SistemaTickets.Application.Transcripciones;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using NAudio.Wave;
using SistemaTickets.Api.Controllers;
using SistemaTickets.Application.Grabaciones;
using SistemaTickets.Infrastructure.Grabaciones;

namespace SistemaTickets.Api.Tests;

public class GrabacionesTests : IDisposable
{
    private readonly DirectoryInfo carpeta = Directory.CreateTempSubdirectory("tickets-audio-");
    private const string Ruta = "/api/grabaciones";

    private sealed class FabricaLocal(string ruta, IServicioTranscripcion? motor = null) : FabricaApi
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Grabaciones:Sincronizar", "true");
            if (motor != null) builder.ConfigureServices(s => s.AddSingleton(motor));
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
        await fabrica.Services.GetRequiredService<SincronizadorGrabaciones>().EjecutarCicloAsync(default);
        var lista = await cliente.GetAsync(Ruta).Ok<Grabacion[]>();
        Assert.Equal(15, lista.Length);
        Assert.Equal("16", lista[0].Id);
        Assert.Equal("2", lista[^1].Id);
        Assert.Equal("Logística", lista[0].Etiqueta);
        Assert.Equal("01234567", lista[0].Telefono);
        Assert.Equal("3050", lista[0].Interno);
        Assert.Equal(1, lista[0].DuracionSegundos);
        Crear(17);
        await fabrica.Services.GetRequiredService<SincronizadorGrabaciones>().EjecutarCicloAsync(default);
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

    [Fact]
    public async Task AudioDevuelveWavCompletoYPermiteSolicitarRangos()
    {
        Crear(1);
        var original = File.ReadAllBytes(carpeta.GetFiles().Single().FullName);
        using var fabrica = new FabricaLocal(carpeta.FullName);
        using var cliente = await fabrica.ClienteConSesion("vpereira");
        const string ruta = Ruta + "/1/audio";
        using var respuesta = await cliente.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("audio/wav", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.True(respuesta.Headers.CacheControl?.NoStore);
        Assert.Equal(original, await respuesta.Content.ReadAsByteArrayAsync());

        cliente.DefaultRequestHeaders.Range = new(4, 43);
        using var parcial = await cliente.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.PartialContent, parcial.StatusCode);
        Assert.Equal($"bytes 4-43/{original.Length}", parcial.Content.Headers.ContentRange?.ToString());
        Assert.Equal(original[4..44], await parcial.Content.ReadAsByteArrayAsync());
        cliente.DefaultRequestHeaders.Range = new(original.Length, null);
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, (await cliente.GetAsync(ruta)).StatusCode);
    }

    [Fact]
    public async Task AudioRequierePermisosYUnIdentificadorValido()
    {
        Crear(1);
        File.WriteAllBytes(Path.Combine(carpeta.FullName, "[]_3050-123_20261222130000(2).wav"), [1]);
        using var fabrica = new FabricaLocal(carpeta.FullName);
        using var anonimo = fabrica.CreateClient();
        using var externo = await fabrica.ClienteConSesion("mtechera");
        using var operador = await fabrica.ClienteConSesion("vpereira");
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.GetAsync(Ruta + "/1/audio")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await externo.GetAsync(Ruta + "/1/audio")).StatusCode);
        foreach (var id in new[] { "2", "999", "otro.wav" })
            Assert.Equal(HttpStatusCode.NotFound, (await operador.GetAsync($"{Ruta}/{id}/audio")).StatusCode);
    }

    [Fact]
    public async Task TranscripcionRequierePermisosGrabacionYModeloValido()
    {
        Crear(1);
        using var fabrica = new FabricaLocal(carpeta.FullName);
        using var anonimo = fabrica.CreateClient();
        using var externo = await fabrica.ClienteConSesion("mtechera");
        using var operador = await fabrica.ClienteConSesion("vpereira");
        const string ruta = Ruta + "/1/transcribir";
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.PostAsync(ruta, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await externo.PostAsync(ruta, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await operador.PostAsync(Ruta + "/99/transcribir", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await operador.PostAsync(ruta + "?modelo=otro", null)).StatusCode);
    }

    [WhisperTests.PruebaLocal]
    public async Task TranscribeLaGrabacionSeleccionadaSinSubirArchivo()
    {
        File.Copy(Environment.GetEnvironmentVariable("WHISPER_WAV")!,
            Path.Combine(carpeta.FullName, "[]_3050-123_20261222213222(1131).wav"));
        using var fabrica = new FabricaLocal(carpeta.FullName);
        using var operador = await fabrica.ClienteConSesion("vpereira");
        var llamada = Assert.Single(await operador.GetAsync(Ruta).Ok<Grabacion[]>());
        foreach (var consulta in new[] { "", "?modelo=SmallQ5" })
        {
            var resultado = await operador.PostAsync($"{Ruta}/{llamada.Id}/transcribir{consulta}", null)
                .Ok<ResultadoPrueba>();
            Assert.Equal("MediumQ5", resultado.Modelo);
            Assert.Equal(consulta != "", resultado.Reutilizada);
            Assert.Equal(llamada.DuracionSegundos, resultado.DuracionAudioSegundos, 2);
            Assert.False(string.IsNullOrWhiteSpace(resultado.Texto));
        }
    }

    private sealed class MotorPrueba : IServicioTranscripcion
    {
        public int Invocaciones;
        public TaskCompletionSource Inicio { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continuar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Fallar { get; set; }

        public async Task<Transcripcion> TranscribirAsync(Stream wav, ModeloTranscripcion? modelo = null,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Invocaciones);
            Inicio.TrySetResult();
            await Continuar.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            if (Fallar) throw new TimeoutException();
            return new Transcripcion("Texto compartido", modelo ?? ModeloTranscripcion.MediumQ5,
                TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(500));
        }
    }

    [Fact]
    public async Task DosOperadoresCompartenUnaSolaTranscripcionInclusoSiLaPidenALaVez()
    {
        Crear(1);
        var motor = new MotorPrueba();
        using var fabrica = new FabricaLocal(carpeta.FullName, motor);
        using var primero = await fabrica.ClienteConSesion("vpereira");
        using var segundo = await fabrica.ClienteConSesion("nacosta");
        using var externo = await fabrica.ClienteConSesion("mtechera");
        const string post = Ruta + "/1/transcribir";
        const string get = Ruta + "/1/transcripcion";
        Assert.Equal(HttpStatusCode.NotFound, (await segundo.GetAsync(get)).StatusCode);
        var solicitud = primero.PostAsync(post, null);
        await motor.Inicio.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var enCurso = Assert.Single(await segundo.GetAsync(Ruta).Ok<Grabacion[]>());
        Assert.Equal("vpereira", enCurso.TranscribiendoPor);
        using var conflicto = await segundo.PostAsync(post + "?modelo=SmallQ5", null);
        Assert.Equal(HttpStatusCode.Conflict, conflicto.StatusCode);
        Assert.Contains("vpereira", await conflicto.Content.ReadAsStringAsync());
        motor.Continuar.SetResult();
        var original = await solicitud.Ok<ResultadoPrueba>();
        var compartida = await segundo.PostAsync(post, null).Ok<ResultadoPrueba>();
        Assert.False(original.Reutilizada);
        Assert.NotNull(original.FechaUtc);
        Assert.Equal(original with { Reutilizada = true }, compartida);
        Assert.True(Assert.Single(await segundo.GetAsync(Ruta).Ok<Grabacion[]>()).TieneTranscripcion);
        Assert.Equal(HttpStatusCode.Forbidden, (await externo.GetAsync(get)).StatusCode);
        carpeta.GetFiles().Single().Delete();
        Assert.Equal(compartida, await segundo.GetAsync(get).Ok<ResultadoPrueba>());
        Assert.Equal(compartida, await segundo.PostAsync(post, null).Ok<ResultadoPrueba>());
        Assert.Equal(1, motor.Invocaciones);
    }

    [Fact]
    public async Task UnFalloNoGuardaTextoNiImpideReintentar()
    {
        Crear(1);
        var motor = new MotorPrueba { Fallar = true };
        motor.Continuar.SetResult();
        using var fabrica = new FabricaLocal(carpeta.FullName, motor);
        using var cliente = await fabrica.ClienteConSesion("vpereira");
        const string post = Ruta + "/1/transcribir?modelo=SmallQ5";
        Assert.Equal(HttpStatusCode.GatewayTimeout, (await cliente.PostAsync(post, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync(Ruta + "/1/transcripcion")).StatusCode);
        motor.Fallar = false;
        var resultado = await cliente.PostAsync(post, null).Ok<ResultadoPrueba>();
        Assert.Equal("SmallQ5", resultado.Modelo);
        Assert.False(resultado.Reutilizada);
        Assert.Equal(2, motor.Invocaciones);
    }

    [Fact]
    public async Task ConservaHistorialSinDuplicadosSiCaeElProveedor()
    {
        var ruta = Directory.CreateDirectory(Path.Combine(carpeta.FullName, "origen"));
        for (int i = 1; i <= 17; i++) Crear(i);
        foreach (var archivo in carpeta.GetFiles()) archivo.CopyTo(Path.Combine(ruta.FullName, archivo.Name));
        using var fabrica = new FabricaLocal(ruta.FullName);
        using var cliente = await fabrica.ClienteConSesion("vpereira");
        var sincronizador = fabrica.Services.GetRequiredService<SincronizadorGrabaciones>();
        await sincronizador.EjecutarCicloAsync(default);
        using var ambito = fabrica.Services.CreateScope();
        var db = ambito.ServiceProvider.GetRequiredService<ContextoTickets>();
        Assert.Equal(17, db.Grabaciones.Count());
        var antes = await cliente.GetAsync(Ruta).Ok<Grabacion[]>();
        Assert.Equal(15, antes.Length);
        Assert.Equal(DateTimeKind.Unspecified, antes[0].FechaHora.Kind);
        ruta.MoveTo(Path.Combine(carpeta.FullName, "fuera-de-linea"));
        await sincronizador.EjecutarCicloAsync(default);
        using var respuesta = await cliente.GetAsync(Ruta);
        Assert.True(respuesta.Headers.Contains("X-Grabaciones-Desactualizadas"));
        Assert.Equal(antes, await respuesta.Content.ReadFromJsonAsync<Grabacion[]>());
    }

    [Fact]
    public async Task AvisaAlOperadorCuandoApareceUnaGrabacion()
    {
        using var fabrica = new FabricaLocal(carpeta.FullName);
        using var cliente = await fabrica.ClienteConSesion("vpereira");
        await using var conexion = new HubConnectionBuilder()
            .WithUrl(new Uri(fabrica.Server.BaseAddress, TicketsHub.Ruta), o =>
            {
                o.HttpMessageHandlerFactory = _ => fabrica.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult(cliente.DefaultRequestHeaders.Authorization?.Parameter);
            }).Build();
        var aviso = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        conexion.On(TicketsHub.GrabacionesCambiaron, () => { aviso.TrySetResult(); });
        await conexion.StartAsync();
        Crear(1);
        await fabrica.Services.GetRequiredService<SincronizadorGrabaciones>().EjecutarCicloAsync(default);
        await aviso.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("1", Assert.Single(await cliente.GetAsync(Ruta).Ok<Grabacion[]>()).Id);
    }

    public void Dispose() => carpeta.Delete(recursive: true);
}
