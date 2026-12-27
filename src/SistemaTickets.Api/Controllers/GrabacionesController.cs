using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaTickets.Api.Seguridad;
using SistemaTickets.Application.Grabaciones;

namespace SistemaTickets.Api.Controllers;

[ApiController]
[Route("api/grabaciones")]
[Authorize(Policy = Politicas.EsOrmen)]
public class GrabacionesController(IProveedorGrabaciones proveedor) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true)]
    [ProducesResponseType<IReadOnlyList<Grabacion>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<IReadOnlyList<Grabacion>>> Listar(CancellationToken cancelacion)
    {
        try
        {
            return Ok(await proveedor.ObtenerUltimasAsync(15, cancelacion));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Problem(statusCode: 503, title: "No se pudo acceder al origen de grabaciones.");
        }
    }
}
