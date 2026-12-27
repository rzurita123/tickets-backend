namespace SistemaTickets.Application.Grabaciones;

public sealed record Grabacion(string Id, DateTime FechaHora, string Interno, string Telefono,
    string? Etiqueta, double DuracionSegundos, bool TieneTranscripcion = false)
{
    public string? TranscribiendoPor { get; init; }
}

public interface IProveedorGrabaciones
{
    string Origen { get; }
    Task<IReadOnlyList<Grabacion>> ObtenerMetadatosAsync(CancellationToken cancelacion);
    // El consumidor debe cerrar el flujo recibido.
    Task<Stream?> AbrirAudioAsync(string id, CancellationToken cancelacion);
}
