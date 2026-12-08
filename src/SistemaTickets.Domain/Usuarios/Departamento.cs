namespace SistemaTickets.Domain.Usuarios;

/// Agrupa las localidades (bancas y agencias) de ORMEN.
public class Departamento
{
    public int Id { get; init; }
    public int Numero { get; init; }
    public required string Nombre { get; set; }
    public bool Activo { get; set; } = true;
}
