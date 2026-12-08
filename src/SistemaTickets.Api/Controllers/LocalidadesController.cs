using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaTickets.Application.Localidades;
using SistemaTickets.Domain.Usuarios;

namespace SistemaTickets.Api.Controllers;

public record LocalidadDto(int Id, string Nombre, bool Activa, int? DepartamentoId, int? NumeroDepartamento, string? Departamento, int Orden);

public record DepartamentoDto(int Id, int Numero, string Nombre, bool Activo)
{
    public static DepartamentoDto Desde(Departamento d) => new(d.Id, d.Numero, d.Nombre, d.Activo);
}

[ApiController]
[Authorize]
public class LocalidadesController(IRepositorioLocalidades localidades) : ControllerBase
{
    [HttpGet("api/localidades")]
    public async Task<IEnumerable<LocalidadDto>> Listar(CancellationToken cancelacion)
    {
        var departamentos = (await localidades.ListarDepartamentosAsync(cancelacion)).ToDictionary(d => d.Id);
        return (await localidades.ListarAsync(cancelacion))
            .Select(l =>
            {
                var d = l.DepartamentoId is int id ? departamentos.GetValueOrDefault(id) : null;
                return new LocalidadDto(l.Id, l.Nombre, l.Activa, d?.Id, d?.Numero, d?.Nombre, l.Orden);
            })
            .OrderBy(l => l.NumeroDepartamento ?? int.MaxValue).ThenBy(l => l.Orden).ThenBy(l => l.Nombre);
    }

    [HttpGet("api/departamentos")]
    public async Task<IEnumerable<DepartamentoDto>> Departamentos(CancellationToken cancelacion) =>
        (await localidades.ListarDepartamentosAsync(cancelacion)).Select(DepartamentoDto.Desde);
}
