using System.Net;
using System.Text.Json;
using SistemaTickets.Api.Controllers;

namespace SistemaTickets.Api.Tests;

public class TranscripcionesTests(FabricaApi fabrica) : IClassFixture<FabricaApi>
{
    private const string Ruta = "/api/transcripciones/probar";

    [Fact]
    public async Task SwaggerPermiteSubirArchivoYAutenticarse()
    {
        using var cliente = fabrica.CreateClient();
        using var documento = JsonDocument.Parse(await cliente.GetStringAsync("/swagger/v1/swagger.json"));
        var raiz = documento.RootElement;
        var post = raiz.GetProperty("paths").GetProperty(Ruta).GetProperty("post");
        var formulario = post.GetProperty("requestBody").GetProperty("content").GetProperty("multipart/form-data");
        Assert.Contains("binary", formulario.ToString());
        Assert.True(raiz.GetProperty("components").GetProperty("securitySchemes").TryGetProperty("Bearer", out _));
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.PostAsync(Ruta, null)).StatusCode);
    }

    [Theory]
    [InlineData("archivo.wav", "SmallQ5")]
    [InlineData("archivo.mp3", "MediumQ5")]
    [InlineData("archivo.wav", "otro")]
    public async Task RechazaEntradasInvalidas(string nombre, string modelo)
    {
        using var cliente = await fabrica.ClienteConSesion("vpereira");
        using var datos = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "audio", nombre } };
        var respuesta = await cliente.PostAsync($"{Ruta}?modelo={modelo}", datos);
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [WhisperTests.PruebaLocal]
    public async Task TranscribeWavPorHttp()
    {
        using var cliente = await fabrica.ClienteConSesion("vpereira");

        foreach (var modelo in new[] { "", "SmallQ5" })
        {
            using var datos = new MultipartFormDataContent
            {
                { new StreamContent(File.OpenRead(Environment.GetEnvironmentVariable("WHISPER_WAV")!)), "audio", "voz.wav" }
            };
            var resultado = await cliente.PostAsync($"{Ruta}?modelo={modelo}", datos).Ok<ResultadoPrueba>();
            Assert.Equal(modelo == "" ? "MediumQ5" : modelo, resultado.Modelo);
            Assert.False(string.IsNullOrWhiteSpace(resultado.Texto));
            Assert.True(resultado.DuracionAudioSegundos > 0);
        }
    }
}
