using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaTickets.Api.Seguridad;
using SistemaTickets.Application.Transcripciones;

namespace SistemaTickets.Api.Controllers;

public record ResultadoPrueba(string Modelo, string Idioma, double DuracionAudioSegundos,
    double TiempoProcesamientoSegundos, string Texto);

[ApiController]
[Route("api/transcripciones")]
[Authorize(Policy = Politicas.EsOrmen)]
public class TranscripcionesController(IServicioTranscripcion servicio, IWebHostEnvironment entorno) : ControllerBase
{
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

        ModeloTranscripcion? elegido = null;
        if (!string.IsNullOrWhiteSpace(modelo))
        {
            if (!Enum.TryParse<ModeloTranscripcion>(modelo, true, out var valor) ||
                !string.Equals(valor.ToString(), modelo.Trim(), StringComparison.OrdinalIgnoreCase) || !Enum.IsDefined(valor))
                return BadRequest("Usá MediumQ5 o SmallQ5, o dejá el modelo vacío.");
            elegido = valor;
        }

        using var flujo = audio.OpenReadStream();
        try
        {
            var resultado = await servicio.TranscribirAsync(flujo, elegido, cancelacion);
            return new ResultadoPrueba(resultado.Modelo.ToString(), "es", resultado.DuracionAudio.TotalSeconds,
                resultado.TiempoProcesamiento.TotalSeconds, resultado.Texto);
        }
        catch (InvalidDataException)
        {
            return BadRequest("Verificá la duración y el formato WAV PCM mono de 16 bits a 8 o 16 kHz.");
        }
        catch (FileNotFoundException)
        {
            return Problem(statusCode: 503, title: "El modelo solicitado no está disponible.");
        }
        catch (TimeoutException)
        {
            return Problem(statusCode: 504, title: "Se agotó el tiempo de transcripción.");
        }
    }
}
