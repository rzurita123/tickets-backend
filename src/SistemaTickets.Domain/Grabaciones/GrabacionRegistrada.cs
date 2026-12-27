namespace SistemaTickets.Domain.Grabaciones;

public sealed class GrabacionRegistrada
{
    public required string Origen { get; init; }
    public required string GrabacionId { get; init; }
    public DateTime FechaHora { get; set; }
    public required string Interno { get; set; }
    public required string Telefono { get; set; }
    public string? Etiqueta { get; set; }
    public double DuracionSegundos { get; set; }
    public DateTime ActualizadaUtc { get; set; }
}
