using SistemaTickets.Api.Configuracion;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaTickets.Api.Seguridad;
using SistemaTickets.Application.Grabaciones;

namespace SistemaTickets.Api.Controllers;

[ApiController]
[Route("api/grabaciones")]
[Authorize(Policy = Politicas.EsOrmen)]
public class GrabacionesController(IProveedorGrabaciones proveedor, ServicioGrabaciones servicio,
    SincronizadorGrabaciones sincronizador) : ControllerBase
{
    [HttpGet("{id}/audio")]
    [ResponseCache(NoStore = true)]
    [ProducesResponseType<FileStreamResult>(StatusCodes.Status200OK, "audio/wav")]
    [ProducesResponseType<FileStreamResult>(StatusCodes.Status206PartialContent, "audio/wav")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status416RangeNotSatisfiable)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Audio(string id, CancellationToken cancelacion)
    {
        try
        {
            var flujo = await proveedor.AbrirAudioAsync(id, cancelacion);
            if (flujo is null) return NotFound();
            return File(flujo, "audio/wav", enableRangeProcessing: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Problem(statusCode: 503, title: "No se pudo acceder al origen de grabaciones.");
        }
    }

    [HttpGet]
    [ResponseCache(NoStore = true)]
    [ProducesResponseType<IReadOnlyList<Grabacion>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<IReadOnlyList<Grabacion>>> Listar(CancellationToken cancelacion)
    {
        var lista = await servicio.ListarAsync(cancelacion);
        if (!sincronizador.Disponible)
        {
            if (lista.Count == 0)
                return Problem(statusCode: 503, title: "No se pudo acceder al origen de grabaciones.");
            Response.Headers["X-Grabaciones-Desactualizadas"] = "true";
        }
        return Ok(lista);
    }
}
