using SistemaTickets.Application.Transcripciones;

namespace SistemaTickets.Infrastructure.Transcripciones;

public sealed class OpcionesWhisper
{
    public string DirectorioModelos { get; set; } = "Modelos";
    public ModeloTranscripcion ModeloPredeterminado { get; set; } = ModeloTranscripcion.MediumQ5;
    public int Hilos { get; set; } = 3;
    public int TiempoLimiteSegundos { get; set; } = 600;
    public int MaximoMinutosAudio { get; set; } = 30;
}
