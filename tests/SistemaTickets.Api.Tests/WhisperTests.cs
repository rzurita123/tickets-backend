using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NAudio.Wave;
using SistemaTickets.Api.Configuracion;
using SistemaTickets.Application.Transcripciones;
using SistemaTickets.Infrastructure.Transcripciones;
using Xunit.Abstractions;

namespace SistemaTickets.Api.Tests;

public sealed class WhisperTests(ITestOutputHelper salida)
{
    private static ServiceProvider CrearServicios(string directorio)
    {
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Whisper:DirectorioModelos"] = directorio }).Build();
        return new ServiceCollection().AddLogging().AddWhisper(configuracion, AppContext.BaseDirectory).BuildServiceProvider();
    }

    private static MemoryStream Audio(int frecuencia, int canales, int segundos = 1)
    {
        using var buffer = new MemoryStream();
        using (var escritor = new WaveFileWriter(buffer, new WaveFormat(frecuencia, 16, canales)))
        {
            escritor.Write(new byte[frecuencia * canales * 2 * segundos]);
        }
        return new MemoryStream(buffer.ToArray());
    }

    [Fact]
    public async Task CancelacionYFormatoInvalidoNoBloqueanElServicio()
    {
        using var servicios = CrearServicios(Guid.NewGuid().ToString());
        var servicio = servicios.GetRequiredService<IServicioTranscripcion>();
        Assert.Same(servicio, servicios.GetRequiredService<IServicioTranscripcion>());
        using var estereo = Audio(8000, 2);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            servicio.TranscribirAsync(estereo, cancellationToken: new CancellationToken(true)));
        await Assert.ThrowsAsync<InvalidDataException>(() => servicio.TranscribirAsync(estereo));
        using var mono = Audio(16000, 1);
        var error = await Assert.ThrowsAsync<FileNotFoundException>(() => servicio.TranscribirAsync(mono));
        Assert.EndsWith("medium-q5_0.bin", error.FileName);
        Assert.True(mono.CanRead);
    }

    [Fact]
    public async Task RechazaAudioQueSuperaElLimite()
    {
        using var servicios = CrearServicios("Modelos");
        servicios.GetRequiredService<OpcionesWhisper>().MaximoMinutosAudio = 1;
        using var audio = Audio(8000, 1, 61);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            servicios.GetRequiredService<IServicioTranscripcion>().TranscribirAsync(audio));
    }

    [PruebaLocal]
    public async Task TranscribeConAmbosModelos()
    {
        using var servicios = CrearServicios(Environment.GetEnvironmentVariable("WHISPER_MODELOS")!);
        var servicio = servicios.GetRequiredService<IServicioTranscripcion>();
        using var audio = File.OpenRead(Environment.GetEnvironmentVariable("WHISPER_WAV")!);
        foreach (var modelo in new ModeloTranscripcion?[] { null, ModeloTranscripcion.SmallQ5 })
        {
            var resultado = await servicio.TranscribirAsync(audio, modelo);
            Assert.Equal(modelo ?? ModeloTranscripcion.MediumQ5, resultado.Modelo);
            Assert.False(string.IsNullOrWhiteSpace(resultado.Texto));
            Assert.True(resultado.DuracionAudio > TimeSpan.Zero);
            salida.WriteLine($"{resultado.Modelo}: {resultado.DuracionAudio}, {resultado.TiempoProcesamiento}, {resultado.Texto.Length} caracteres");
        }
    }

    private sealed class PruebaLocalAttribute : FactAttribute
    {
        public PruebaLocalAttribute()
        {
            if (Environment.GetEnvironmentVariable("WHISPER_WAV") == null ||
                Environment.GetEnvironmentVariable("WHISPER_MODELOS") == null)
                Skip = "Requiere WHISPER_WAV y WHISPER_MODELOS.";
        }
    }
}

