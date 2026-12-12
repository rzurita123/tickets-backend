using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SistemaTickets.Application.Soluciones;

/// Tratamiento del texto para comparar descripciones.
public static partial class TextoBusqueda
{
    /// Palabras que no aportan al comparar descripciones.
    private static readonly HashSet<string> Vacias = new(
        ("a al algo algun alguna algunas alguno algunos ante antes asi aun aunque bien cada como con contra cual cuando de del desde donde dos "
        + "el ella ellas ellos en entre era es esa ese eso esta estaba estan estar este esto estos fue fueron ha hace hacer han hay hasta la las "
        + "le les lo los mas me mi mientras muy nada ni no nos o otra otro otros otras para pero poco por porque puede pueden que se sea segun "
        + "ser si sin sobre solo son su sus tambien tiene tienen todo todos todas tras un una uno unos unas y ya "
        + "agencia agencias cliente clientes sistema dia dias hoy ayer favor hola gracias sigue siguen dice dicen quedo queda nuestro nuestra "
        + "nuestros vez veces mal").Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// Minúsculas, sin tildes, signos ni marcas de imagen o formato.
    public static string Normalizar(string? texto)
    {
        var sb = new StringBuilder();
        foreach (var c in Marcas().Replace(texto ?? string.Empty, " ").ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            sb.Append(char.IsAsciiLetterOrDigit(c) ? c : ' ');
        }

        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// Palabras significativas, en el orden en que aparecen.
    public static IEnumerable<string> Terminos(string? texto) =>
        Normalizar(texto).Split(' ').Where(p => p.Length >= 3 && !Vacias.Contains(p));

    /// Raíz aproximada: alcanza para que "imprime" e "imprimir" coincidan.
    public static string Raiz(string palabra) => palabra.Length >= 6 ? palabra[..5] : palabra;

    public static HashSet<string> Raices(string? texto) => Terminos(texto).Select(Raiz).ToHashSet();

    [GeneratedRegex(@"\[\[imagen:[A-Za-z0-9_-]+\]\]|\[/?(?:b|i|color|resaltado)(?:=#[0-9a-fA-F]{6})?\]")]
    private static partial Regex Marcas();
}
