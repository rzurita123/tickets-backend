using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaTickets.Api.Seguridad;
using SistemaTickets.Application.Grabaciones;
using SistemaTickets.Application.Transcripciones;

namespace SistemaTickets.Api.Controllers;

public record ResultadoPrueba(string Modelo, string Idioma, double DuracionAudioSegundos,
    double TiempoProcesamientoSegundos, string Texto, bool Reutilizada = false, DateTime? FechaUtc = null);

[ApiController]
[Route("api/transcripciones")]
[Authorize(Policy = Politicas.EsOrmen)]
public class TranscripcionesController(IServicioTranscripcion servicio, IWebHostEnvironment entorno,
    ServicioGrabaciones grabaciones, IUsuarioActual actual) : ControllerBase
{
    [HttpGet("~/api/grabaciones/{id}/transcripcion")]
    [ResponseCache(NoStore = true)]
    [ProducesResponseType<ResultadoPrueba>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ResultadoPrueba>> Consultar(string id, CancellationToken cancelacion)
    {
        var datos = await grabaciones.ConsultarAsync(id, cancelacion);
        if (datos is null) return NotFound();
        return Respuesta(datos, true);
    }

    private static ResultadoPrueba Respuesta(SistemaTickets.Domain.Grabaciones.TranscripcionGuardada datos, bool reutilizada) =>
        new(datos.Modelo, datos.Idioma, datos.DuracionAudioSegundos, datos.TiempoProcesamientoSegundos,
            datos.Texto, reutilizada, datos.FechaUtc);

    [HttpPost("~/api/grabaciones/{id}/transcribir")]
    [ResponseCache(NoStore = true)]
    [ProducesResponseType<ResultadoPrueba>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status504GatewayTimeout)]
    public async Task<ActionResult<ResultadoPrueba>> TranscribirGrabacion(string id,
        [FromQuery] string? modelo, CancellationToken cancelacion)
    {
        return await Transcribir(null, modelo, cancelacion, id);
    }

    [HttpPost("probar")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(64 * 1024 * 1024)]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<ResultadoPrueba>> Probar(IFormFile audio,
        [FromQuery] string? modelo, CancellationToken cancelacion)
    {
        if (!entorno.IsDevelopment()) return NotFound();
        if (audio.Length == 0 || !audio.FileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            return BadRequest("Seleccioná un archivo WAV con audio.");

        using var flujo = audio.OpenReadStream();
        return await Transcribir(flujo, modelo, cancelacion);
    }

    private async Task<ActionResult<ResultadoPrueba>> Transcribir(Stream? flujo, string? modelo,
        CancellationToken cancelacion, string? id = null)
    {
        ModeloTranscripcion? elegido = null;
        if (!string.IsNullOrWhiteSpace(modelo))
        {
            if (!Enum.TryParse<ModeloTranscripcion>(modelo, true, out var valor) ||
                !string.Equals(valor.ToString(), modelo.Trim(), StringComparison.OrdinalIgnoreCase) || !Enum.IsDefined(valor))
                return BadRequest("Usá MediumQ5 o SmallQ5, o dejá el modelo vacío.");
            elegido = valor;
        }

        try
        {
            if (id != null)
            {
                var usuario = await actual.ObtenerAsync(cancelacion);
                var (datos, reutilizada) = await grabaciones.TranscribirAsync(id, usuario.Id, usuario.NombreUsuario, elegido, cancelacion);
                if (datos is null) return NotFound();
                return Respuesta(datos, reutilizada);
            }
            ArgumentNullException.ThrowIfNull(flujo);
            var resultado = await servicio.TranscribirAsync(flujo, elegido, cancelacion);
            return new ResultadoPrueba(resultado.Modelo.ToString(), "es", resultado.DuracionAudio.TotalSeconds,
                resultado.TiempoProcesamiento.TotalSeconds, resultado.Texto);
        }
        catch (TranscripcionEnCursoException ex)
        {
            return Conflict(new { transcribiendoPor = ex.Operador });
        }
        catch (InvalidDataException)
        {
            return BadRequest("Verificá la duración y el formato WAV PCM mono de 16 bits a 8 o 16 kHz.");
        }
        catch (FileNotFoundException)
        {
            return Problem(statusCode: 503, title: "El modelo solicitado no está disponible.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Problem(statusCode: 503, title: "No se pudo acceder al origen de grabaciones.");
        }
        catch (TimeoutException)
        {
            return Problem(statusCode: 504, title: "Se agotó el tiempo de transcripción.");
        }
    }
}
