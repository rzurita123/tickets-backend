using System.Globalization;
using System.Text.RegularExpressions;
using NAudio.Wave;
using SistemaTickets.Application.Grabaciones;

namespace SistemaTickets.Infrastructure.Grabaciones;

public sealed partial class ProveedorGrabacionesLocal(string? directorio) : IProveedorGrabaciones
{
    [GeneratedRegex(@"^\[(?<etiqueta>.*)\]_(?<interno>[0-9]+)-(?<telefono>[0-9]+)_(?<fecha>[0-9]{14})\((?<id>[0-9]+)\)$")]
    private static partial Regex Patron();

    public Task<IReadOnlyList<Grabacion>> ObtenerUltimasAsync(int cantidad, CancellationToken cancelacion)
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
            if (datos != null) candidatos.Add((archivo, datos));
        }

        var resultado = new List<Grabacion>();
        var vistos = new HashSet<string>();
        foreach (var (archivo, datos) in candidatos.OrderByDescending(x => x.Datos.FechaHora)
            .ThenByDescending(x => x.Datos.Id.Length).ThenByDescending(x => x.Datos.Id, StringComparer.Ordinal)
            .ThenBy(x => x.Archivo.Name, StringComparer.Ordinal))
        {
            cancelacion.ThrowIfCancellationRequested();
            if (resultado.Count >= cantidad) break;
            if (vistos.Contains(datos.Id)) continue;
            var duracion = LeerDuracion(archivo);
            if (duracion is null) continue;
            vistos.Add(datos.Id);
            resultado.Add(datos with { DuracionSegundos = duracion.Value });
        }
        return Task.FromResult<IReadOnlyList<Grabacion>>(resultado);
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

    private static double? LeerDuracion(FileInfo archivo)
    {
        try
        {
            using var flujo = archivo.Open(FileMode.Open, FileAccess.Read, FileShare.Read);
            using var cabecera = new BinaryReader(flujo, System.Text.Encoding.ASCII, leaveOpen: true);
            if (flujo.Length < 44) return null;
            flujo.Position = 4;
            if (cabecera.ReadUInt32() + 8L > flujo.Length) return null;
            flujo.Position = 0;
            using var wav = new WaveFileReader(flujo);
            if (wav.Length == 0 || wav.WaveFormat.AverageBytesPerSecond <= 0) return null;
            return wav.TotalTime.TotalSeconds;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException
            or ArgumentException or OverflowException or UnauthorizedAccessException)
        {
            // Una copia en curso o una cabecera inválida no debe interrumpir el listado.
            return null;
        }
    }
}
