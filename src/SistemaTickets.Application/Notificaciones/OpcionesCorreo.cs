namespace SistemaTickets.Application.Notificaciones;

public class OpcionesCorreo
{
    public const string Seccion = "Correo";

    public string? Endpoint { get; set; }

    public string? CadenaConexion { get; set; }

    public string? Remitente { get; set; }

    public string? UrlSitio { get; set; }

    public string[] Copias { get; set; } = [];

    public int SegundosEntreEnvios { get; set; } = 15;

    public int HorasAntiguedadMaxima { get; set; } = 24;

    public int MaxIntentos { get; set; } = 3;

    public bool Configurado =>
        !string.IsNullOrWhiteSpace(Remitente)
        && (!string.IsNullOrWhiteSpace(Endpoint) || !string.IsNullOrWhiteSpace(CadenaConexion));
}
