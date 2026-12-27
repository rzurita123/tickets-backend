using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SistemaTickets.Application.Transcripciones;
using Whisper.net;

namespace SistemaTickets.Infrastructure.Transcripciones;

public sealed class ServicioWhisper(OpcionesWhisper opciones, ILogger<ServicioWhisper> logger)
    : IServicioTranscripcion, IDisposable
{
    private readonly SemaphoreSlim turno = new(1, 1);
    private WhisperFactory? fabrica;
    private ModeloTranscripcion? activo;

    public async Task<Transcripcion> TranscribirAsync(Stream wav, ModeloTranscripcion? modelo = null,
        CancellationToken cancellationToken = default)
    {
        var elegido = modelo ?? opciones.ModeloPredeterminado;
        await turno.WaitAsync(cancellationToken);
        try
        {
            var reloj = Stopwatch.StartNew();
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limite.CancelAfter(TimeSpan.FromSeconds(opciones.TiempoLimiteSegundos));
            var muestras = AudioWhisper.Leer(wav, opciones.MaximoMinutosAudio, limite.Token);
            var duracion = TimeSpan.FromSeconds((double)muestras.Length / AudioWhisper.Frecuencia);
            var motor = Cargar(elegido);
            limite.Token.ThrowIfCancellationRequested();
            await using var procesador = motor.CreateBuilder().WithLanguage("es").WithThreads(opciones.Hilos).Build();
            var segmentos = new List<string>();
            await foreach (var segmento in procesador.ProcessAsync(muestras, limite.Token))
            {
                if (!string.IsNullOrWhiteSpace(segmento.Text)) segmentos.Add(segmento.Text.Trim());
            }
            limite.Token.ThrowIfCancellationRequested();
            logger.LogInformation("Whisper {Modelo}: audio de {Duracion} procesado en {Tiempo}", elegido, duracion, reloj.Elapsed);
            return new Transcripcion(string.Join(" ", segmentos), elegido, duracion, reloj.Elapsed);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("Se agotó el tiempo de transcripción.", ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Falló la transcripción con {Modelo}", elegido);
            throw;
        }
        finally
        {
            turno.Release();
        }
    }

    private WhisperFactory Cargar(ModeloTranscripcion modelo)
    {
        if (activo == modelo && fabrica != null) return fabrica;
        var archivo = modelo switch
        {
            ModeloTranscripcion.MediumQ5 => "medium-q5_0.bin",
            ModeloTranscripcion.SmallQ5 => "small-q5_1.bin",
            _ => throw new ArgumentOutOfRangeException(nameof(modelo))
        };
        var ruta = Path.Combine(opciones.DirectorioModelos, archivo);
        if (!File.Exists(ruta)) throw new FileNotFoundException("No se encontró el modelo de Whisper.", ruta);

        fabrica?.Dispose();
        fabrica = null;
        fabrica = WhisperFactory.FromPath(ruta, new WhisperFactoryOptions { UseGpu = false });
        activo = modelo;
        return fabrica;
    }

    public void Dispose()
    {
        fabrica?.Dispose();
        turno.Dispose();
    }
}
