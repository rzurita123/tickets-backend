namespace SistemaTickets.Application.Transcripciones;

public enum ModeloTranscripcion { MediumQ5, SmallQ5 }

public sealed record Transcripcion(string Texto, ModeloTranscripcion Modelo, TimeSpan DuracionAudio, TimeSpan TiempoProcesamiento);

public interface IServicioTranscripcion
{
    // El llamador conserva la propiedad del WAV y debe permitir búsqueda en el flujo.
    Task<Transcripcion> TranscribirAsync(Stream wav, ModeloTranscripcion? modelo = null,
        CancellationToken cancellationToken = default);
}
