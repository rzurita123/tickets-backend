using SistemaTickets.Application.Transcripciones;
using SistemaTickets.Domain.Grabaciones;

namespace SistemaTickets.Application.Grabaciones;

// Compartido por las solicitudes de la instancia. El motor admite una llamada por vez.
public sealed class TurnoTranscripcion : IDisposable
{
    internal SemaphoreSlim Semaforo { get; } = new(1, 1);
    public void Dispose() => Semaforo.Dispose();
}

public sealed class ServicioGrabaciones(IProveedorGrabaciones proveedor, IRepositorioTranscripciones repositorio,
    IRepositorioGrabaciones catalogo, IServicioTranscripcion motor, TurnoTranscripcion turno, TimeProvider reloj)
{
    public Task<IReadOnlyList<Grabacion>> ListarAsync(CancellationToken ct) =>
        catalogo.UltimasAsync(proveedor.Origen, 15, ct);

    public Task<TranscripcionGuardada?> ConsultarAsync(string id, CancellationToken ct) =>
        repositorio.BuscarAsync(proveedor.Origen, id, ct);

    public async Task<(TranscripcionGuardada? Datos, bool Reutilizada)> TranscribirAsync(
        string id, int usuarioId, ModeloTranscripcion? modelo, CancellationToken ct)
    {
        var guardada = await ConsultarAsync(id, ct);
        if (guardada != null) return (guardada, true);

        await turno.Semaforo.WaitAsync(ct);
        try
        {
            // Otra solicitud pudo haber terminado mientras esperábamos el turno.
            guardada = await ConsultarAsync(id, ct);
            if (guardada != null) return (guardada, true);

            await using var audio = await proveedor.AbrirAudioAsync(id, ct);
            if (audio is null) return (null, false);
            var resultado = await motor.TranscribirAsync(audio, modelo, ct);
            if (string.IsNullOrWhiteSpace(resultado.Texto))
                throw new InvalidDataException("No se obtuvo texto de la grabación.");

            var nueva = new TranscripcionGuardada
            {
                Origen = proveedor.Origen, GrabacionId = id, SolicitadaPorId = usuarioId,
                FechaUtc = reloj.GetUtcNow().UtcDateTime, Modelo = resultado.Modelo.ToString(),
                Idioma = "es", Texto = resultado.Texto,
                DuracionAudioSegundos = resultado.DuracionAudio.TotalSeconds,
                TiempoProcesamientoSegundos = resultado.TiempoProcesamiento.TotalSeconds
            };
            var confirmada = await repositorio.GuardarAsync(nueva, ct);
            return (confirmada, !ReferenceEquals(confirmada, nueva));
        }
        finally
        {
            turno.Semaforo.Release();
        }
    }
}
