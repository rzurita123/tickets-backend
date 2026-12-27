using System.Globalization;
using System.Text.RegularExpressions;
using NAudio.Wave;
using SistemaTickets.Application.Grabaciones;

namespace SistemaTickets.Infrastructure.Grabaciones;

public sealed partial class ProveedorGrabacionesLocal(string? directorio) : IProveedorGrabaciones
{
    public string Origen => "Local";

    [GeneratedRegex(@"^\[(?<etiqueta>.*)\]_(?<interno>[0-9]+)-(?<telefono>[0-9]+)_(?<fecha>[0-9]{14})\((?<id>[0-9]+)\)$")]
    private static partial Regex Patron();

    public Task<IReadOnlyList<Grabacion>> ObtenerUltimasAsync(int cantidad, CancellationToken cancelacion)
    {
        var resultado = new List<Grabacion>();
        var vistos = new HashSet<string>();
        foreach (var (archivo, datos) in Candidatos(null, cancelacion))
        {
            cancelacion.ThrowIfCancellationRequested();
            if (resultado.Count >= cantidad) break;
            if (vistos.Contains(datos.Id)) continue;
            using var flujo = AbrirValido(archivo, out var duracion);
            if (flujo is null) continue;
            vistos.Add(datos.Id);
            resultado.Add(datos with { DuracionSegundos = duracion });
        }
        return Task.FromResult<IReadOnlyList<Grabacion>>(resultado);
    }

    public Task<Stream?> AbrirAudioAsync(string id, CancellationToken cancelacion)
    {
        foreach (var (archivo, _) in Candidatos(id, cancelacion))
        {
            cancelacion.ThrowIfCancellationRequested();
            var flujo = AbrirValido(archivo, out _);
            if (flujo != null) return Task.FromResult<Stream?>(flujo);
        }
        return Task.FromResult<Stream?>(null);
    }

    private IEnumerable<(FileInfo Archivo, Grabacion Datos)> Candidatos(string? id, CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(directorio))
            throw new DirectoryNotFoundException("No se configuró el directorio de grabaciones.");

        var archivos = new DirectoryInfo(directorio).EnumerateFiles("*.wav", new EnumerationOptions
        {
            MatchCasing = MatchCasing.CaseInsensitive,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = false
        });
        var candidatos = new List<(FileInfo Archivo, Grabacion Datos)>();
        foreach (var archivo in archivos)
        {
            cancelacion.ThrowIfCancellationRequested();
            var datos = Interpretar(archivo.Name);
            if (datos != null && (id == null || datos.Id == id)) candidatos.Add((archivo, datos));
        }

        return candidatos.OrderByDescending(x => x.Datos.FechaHora)
            .ThenByDescending(x => x.Datos.Id.Length).ThenByDescending(x => x.Datos.Id, StringComparer.Ordinal)
            .ThenBy(x => x.Archivo.Name, StringComparer.Ordinal);
    }

    private static Grabacion? Interpretar(string nombre)
    {
        var m = Patron().Match(Path.GetFileNameWithoutExtension(nombre));
        if (!m.Success || !DateTime.TryParseExact(m.Groups["fecha"].Value, "yyyyMMddHHmmss",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha)) return null;

        var etiqueta = m.Groups["etiqueta"].Value.Trim();
        return new Grabacion(m.Groups["id"].Value, fecha, m.Groups["interno"].Value,
            m.Groups["telefono"].Value, etiqueta.Length == 0 ? null : etiqueta, 0);
    }

    private static Stream? AbrirValido(FileInfo archivo, out double duracion)
    {
        duracion = 0;
        FileStream? flujo = null;
        try
        {
            flujo = archivo.Open(FileMode.Open, FileAccess.Read, FileShare.Read);
            using var cabecera = new BinaryReader(flujo, System.Text.Encoding.ASCII, leaveOpen: true);
            if (flujo.Length < 44) return null;
            flujo.Position = 4;
            if (cabecera.ReadUInt32() + 8L > flujo.Length) return null;
            flujo.Position = 0;
            using var wav = new WaveFileReader(flujo);
            if (wav.Length == 0 || wav.WaveFormat.AverageBytesPerSecond <= 0) return null;
            duracion = wav.TotalTime.TotalSeconds;
            flujo.Position = 0;
            var resultado = flujo;
            flujo = null;
            return resultado;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException
            or ArgumentException or OverflowException or UnauthorizedAccessException)
        {
            // Una copia en curso o una cabecera inválida no debe interrumpir el listado.
            return null;
        }
        finally
        {
            flujo?.Dispose();
        }
    }
}
