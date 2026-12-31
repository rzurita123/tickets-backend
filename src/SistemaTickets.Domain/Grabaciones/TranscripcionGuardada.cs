namespace SistemaTickets.Domain.Grabaciones;

public sealed class TranscripcionGuardada
{
    public required string Origen { get; init; }
    public required string GrabacionId { get; init; }
    public required int SolicitadaPorId { get; init; }
    public required DateTime FechaUtc { get; init; }
    public required string Modelo { get; init; }
    public required string Idioma { get; init; }
    public required string Texto { get; init; }
    public required double DuracionAudioSegundos { get; init; }
    public required double TiempoProcesamientoSegundos { get; init; }
}
