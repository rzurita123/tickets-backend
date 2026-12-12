using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using SistemaTickets.Domain.Notificaciones;

namespace SistemaTickets.Application.Notificaciones;

public static class PlantillaCorreo
{
    private const string Fuente = "'Source Sans 3','Segoe UI',Roboto,Helvetica,Arial,sans-serif";
    private const string EstadoActual = "Estado actual: ";

    private static readonly HtmlEncoder Codificador = HtmlEncoder.Create(UnicodeRanges.All);

    private static readonly Dictionary<string, (string Fondo, string Texto)> ColoresEstado = new()
    {
        ["Borrador"] = ("#EEF1F4", "#4A5866"),
        ["Abierto"] = ("#E4EEF6", "#1D5F8F"),
        ["En curso"] = ("#FBF4E3", "#7A5C12"),
        ["Bloqueado"] = ("#FBE9E9", "#9C2B2B"),
        ["Cerrado"] = ("#E6F2E8", "#2E6B3A"),
    };

    public static CorreoSaliente Armar(Notificacion notificacion, int? numeroTicket, string? urlSitio, string? copiaPara = null)
    {
        var sitio = string.IsNullOrWhiteSpace(urlSitio) ? null : urlSitio.Trim().TrimEnd('/');
        var enlace = sitio is not null && numeroTicket is int n ? $"{sitio}/#/tickets/{n}" : null;
        var texto = notificacion.Cuerpo;
        if (enlace is not null)
        {
            texto = texto.Contains(AvisosTicket.LineaDetalle)
                ? texto.Replace(AvisosTicket.LineaDetalle, $"{AvisosTicket.LineaDetalle}\n{enlace}")
                : $"{texto}\n\n{enlace}";
        }

        if (copiaPara is null)
        {
            return new CorreoSaliente(notificacion.Destino, notificacion.Asunto, texto, Html(notificacion, notificacion.Asunto, null, numeroTicket, sitio, enlace));
        }

        var aviso = $"Copia del aviso enviado a {notificacion.Destino}.";
        var asunto = $"[Copia] {notificacion.Asunto}";
        return new CorreoSaliente(copiaPara, asunto, $"{aviso}\n\n{texto}", Html(notificacion, asunto, aviso, numeroTicket, sitio, enlace));
    }

    private static string Html(Notificacion notificacion, string asuntoCorreo, string? aviso, int? numeroTicket, string? sitio, string? enlace)
    {
        var bloques = notificacion.Cuerpo.Replace("\r\n", "\n").Split("\n\n");
        var linea = Array.IndexOf(bloques, AvisosTicket.LineaDetalle);
        var cuerpo = new StringBuilder();
        string? firma = null;
        string? resumen = null;

        if (linea >= 2 && linea < bloques.Length - 1)
        {
            cuerpo.Append(Parrafo(bloques[0]));
            cuerpo.Append(Resumen(bloques[1]));
            resumen = bloques[1].Split('\n')[0];
            if (linea > 2)
            {
                cuerpo.Append(Recuadro(string.Join("\n\n", bloques[2..linea])));
            }

            cuerpo.Append(enlace is null ? Parrafo(bloques[linea]) : Boton(enlace, numeroTicket));
            firma = string.Join("\n\n", bloques[(linea + 1)..]);
        }
        else
        {
            foreach (var bloque in bloques)
            {
                cuerpo.Append(Parrafo(bloque));
            }

            if (enlace is not null)
            {
                cuerpo.Append(Boton(enlace, numeroTicket));
            }
        }

        var asunto = Codificar(notificacion.Asunto);
        var copia = aviso is null
            ? string.Empty
            : $"<p style=\"margin:0 0 18px;padding:10px 14px;background:#FBF4E3;border-radius:10px;font-size:13px;color:#7A5C12;\">{Codificar(aviso)}</p>";
        return $"""
            <!DOCTYPE html>
            <html lang="es">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="color-scheme" content="light">
            <title>{Codificar(asuntoCorreo)}</title>
            </head>
            <body style="margin:0;padding:0;background:#EDEFF2;">
            <div style="display:none;max-height:0;overflow:hidden;opacity:0;color:#EDEFF2;">{Codificar(resumen ?? notificacion.Asunto)}</div>
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background:#EDEFF2;">
            <tr><td align="center" style="padding:28px 12px;">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="max-width:600px;background:#FFFFFF;border:1px solid #DCE3EA;border-radius:14px;overflow:hidden;font-family:{Fuente};">
            <tr><td style="background:#285D83;padding:18px 28px;">{Marca(sitio)}</td></tr>
            <tr><td style="height:4px;line-height:4px;font-size:0;background:#D6B169;">&nbsp;</td></tr>
            <tr><td style="padding:28px 28px 8px;font-family:{Fuente};font-size:16px;line-height:1.5;color:#3A4753;">
            {copia}
            <h1 style="margin:0 0 18px;font-family:{Fuente};font-size:22px;line-height:1.3;font-weight:600;color:#1C3A5A;">{asunto}</h1>
            {cuerpo}
            </td></tr>
            {Firma(firma)}
            </table>
            <p style="max-width:600px;margin:16px auto 0;font-family:{Fuente};font-size:12px;line-height:1.5;color:#5F6E7C;text-align:center;">Este correo lo envía automáticamente el Sistema de tickets de ORMEN. No hace falta responderlo.</p>
            </td></tr>
            </table>
            </body>
            </html>
            """;
    }

    private static string Marca(string? sitio)
    {
        var logo = sitio is null
            ? "<span style=\"font-family:" + Fuente + ";font-size:22px;font-weight:700;letter-spacing:.08em;color:#FFFFFF;\">ORMEN</span>"
            : $"<a href=\"{Codificar(sitio)}/\" style=\"text-decoration:none;\"><img src=\"{Codificar(sitio)}/assets/logo-ormen.png\" width=\"133\" height=\"30\" alt=\"ORMEN\" style=\"display:block;border:0;height:30px;width:133px;font-family:{Fuente};font-size:20px;font-weight:700;color:#FFFFFF;\"></a>";
        return $"""
            <table role="presentation" cellpadding="0" cellspacing="0" border="0"><tr>
            <td style="vertical-align:middle;">{logo}</td>
            <td style="vertical-align:middle;padding:0 12px;"><div style="width:1px;height:24px;background:#6F93AE;"></div></td>
            <td style="vertical-align:middle;font-family:{Fuente};font-size:15px;color:#DCE6EE;white-space:nowrap;">Sistema de tickets</td>
            </tr></table>
            """;
    }

    private static string Resumen(string bloque)
    {
        var html = new StringBuilder();
        foreach (var linea in bloque.Split('\n'))
        {
            var estado = linea.StartsWith(EstadoActual, StringComparison.Ordinal) ? linea[EstadoActual.Length..].TrimEnd('.') : null;
            if (estado is not null && ColoresEstado.TryGetValue(estado, out var colores))
            {
                html.Append($"<p style=\"margin:0 0 14px;\">Estado actual: <span style=\"display:inline-block;padding:3px 12px;border-radius:999px;background:{colores.Fondo};color:{colores.Texto};font-size:13px;font-weight:600;line-height:1.4;white-space:nowrap;\">{Codificar(estado)}</span></p>");
            }
            else
            {
                html.Append(Parrafo(linea));
            }
        }

        return html.ToString();
    }

    private static string Parrafo(string texto) =>
        $"<p style=\"margin:0 0 14px;\">{Lineas(texto)}</p>";

    private static string Recuadro(string texto) =>
        $"<div style=\"margin:6px 0 18px;padding:14px 16px;background:#F7F9FB;border:1px solid #EEF2F5;border-left:4px solid #1D78B4;border-radius:10px;color:#1C3A5A;\">{Lineas(texto)}</div>";

    private static string Boton(string enlace, int? numeroTicket)
    {
        var href = Codificar(enlace);
        var texto = numeroTicket is int n ? $"Ver el ticket #{n}" : "Ver el ticket";
        return $"""
            <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="margin:22px 0 10px;"><tr>
            <td style="border-radius:999px;background:#1D78B4;"><a href="{href}" style="display:inline-block;padding:12px 26px;border-radius:999px;font-family:{Fuente};font-size:15px;font-weight:600;line-height:1;color:#FFFFFF;text-decoration:none;">{texto}</a></td>
            </tr></table>
            """;
    }

    private static string Firma(string? firma) => firma is null
        ? string.Empty
        : $"<tr><td style=\"padding:8px 28px 26px;font-family:{Fuente};\"><div style=\"border-top:1px solid #EEF2F5;padding-top:14px;font-size:14px;color:#5F6E7C;\">{Lineas(firma)}</div></td></tr>";

    private static string Lineas(string texto) =>
        string.Join("<br>", texto.Split('\n').Select(Codificar));

    private static string Codificar(string texto) => Codificador.Encode(texto);
}
