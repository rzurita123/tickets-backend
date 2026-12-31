using SistemaTickets.Application.Transcripciones;
using SistemaTickets.Domain.Grabaciones;

namespace SistemaTickets.Application.Grabaciones;

public interface IAvisosTranscripcion
{
    Task AvisarAsync();
}

public sealed class TranscripcionEnCursoException(string operador) : Exception()
{
    public string Operador { get; } = operador;
}

// Compartido por las solicitudes de la instancia. El motor admite una llamada por vez.
public sealed class TurnoTranscripcion : IDisposable
{
    private readonly Dictionary<(string, string), string> reservas = new();

    internal string? Operador(string origen, string id)
    {
        lock (reservas) return reservas.GetValueOrDefault((origen, id));
    }

    internal void Reservar(string origen, string id, string operador)
    {
        lock (reservas)
        {
            if (!reservas.TryAdd((origen, id), operador))
                throw new TranscripcionEnCursoException(reservas[(origen, id)]);
        }
    }

    internal void Liberar(string origen, string id)
    {
        lock (reservas) reservas.Remove((origen, id));
    }

    internal SemaphoreSlim Semaforo { get; } = new(1, 1);
    public void Dispose() => Semaforo.Dispose();
}

public sealed class ServicioGrabaciones(IProveedorGrabaciones proveedor, IRepositorioTranscripciones repositorio,
    IRepositorioGrabaciones catalogo, IServicioTranscripcion motor, TurnoTranscripcion turno, TimeProvider reloj, IAvisosTranscripcion avisos)
{
    public async Task<IReadOnlyList<Grabacion>> ListarAsync(CancellationToken ct)
    {
        var lista = await catalogo.UltimasAsync(proveedor.Origen, 15, ct);
        return lista.Select(g => g with
        {
            TranscribiendoPor = g.TieneTranscripcion ? null : turno.Operador(proveedor.Origen, g.Id)
        }).ToArray();
    }

    public Task<TranscripcionGuardada?> ConsultarAsync(string id, CancellationToken ct) =>
        repositorio.BuscarAsync(proveedor.Origen, id, ct);

    public async Task<(TranscripcionGuardada? Datos, bool Reutilizada)> TranscribirAsync(
        string id, int usuarioId, string operador, ModeloTranscripcion? modelo, CancellationToken ct)
    {
        var guardada = await ConsultarAsync(id, ct);
        if (guardada != null) return (guardada, true);

        turno.Reservar(proveedor.Origen, id, operador);
        try
        {
            await avisos.AvisarAsync();
            return await ProcesarAsync(id, usuarioId, modelo, ct);
        }
        finally
        {
            turno.Liberar(proveedor.Origen, id);
            await avisos.AvisarAsync();
        }
    }

    private async Task<(TranscripcionGuardada? Datos, bool Reutilizada)> ProcesarAsync(
        string id, int usuarioId, ModeloTranscripcion? modelo, CancellationToken ct)
    {
        await turno.Semaforo.WaitAsync(ct);
        try
        {
            // Otra solicitud pudo haber terminado mientras esperábamos el turno.
            var guardada = await ConsultarAsync(id, ct);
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
