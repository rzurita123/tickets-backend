using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace SistemaTickets.Infrastructure.Transcripciones;

internal static class AudioWhisper
{
    public const int Frecuencia = 16000;

    private static WaveFileReader Abrir(Stream wav)
    {
        try
        {
            return new WaveFileReader(wav);
        }
        catch (Exception ex) when (ex is FormatException or EndOfStreamException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException("Cabecera WAV inválida.", ex);
        }
    }

    public static float[] Leer(Stream wav, int maximoMinutos, CancellationToken token)
    {
        if (!wav.CanRead || !wav.CanSeek)
            throw new ArgumentException("Se requiere un WAV legible con acceso aleatorio.", nameof(wav));

        wav.Position = 0;
        using var lector = Abrir(wav);
        var formato = lector.WaveFormat;
        if (formato.Encoding != WaveFormatEncoding.Pcm || formato.BitsPerSample != 16 ||
            formato.Channels != 1 || formato.SampleRate is not (8000 or Frecuencia) ||
            formato.BlockAlign != 2 || lector.Length == 0 || lector.Length % 2 != 0)
            throw new InvalidDataException("Se requiere WAV PCM mono de 16 bits a 8 o 16 kHz con audio.");

        long cantidad = lector.Length / 2 * (Frecuencia / formato.SampleRate);
        if (cantidad > maximoMinutos * 60L * Frecuencia)
            throw new InvalidDataException("La grabación supera la duración permitida.");

        ISampleProvider origen = lector.ToSampleProvider();
        if (formato.SampleRate != Frecuencia)
            origen = new WdlResamplingSampleProvider(origen, Frecuencia);

        var muestras = new float[cantidad];
        int leidas = 0;
        while (leidas < muestras.Length)
        {
            token.ThrowIfCancellationRequested();
            int n = origen.Read(muestras, leidas, Math.Min(Frecuencia, muestras.Length - leidas));
            if (n == 0) break;
            leidas += n;
        }
        if (leidas == 0) throw new InvalidDataException("No se pudo leer el audio.");
        return leidas == muestras.Length ? muestras : muestras[..leidas];
    }
}
