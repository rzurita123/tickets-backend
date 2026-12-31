using SistemaTickets.Application.Transcripciones;
using SistemaTickets.Infrastructure.Transcripciones;
using SistemaTickets.Api.Controllers;
using SistemaTickets.Api.Correo;
using SistemaTickets.Api.Seguridad;
using SistemaTickets.Application.Catalogos;
using SistemaTickets.Application.Favoritos;
using SistemaTickets.Application.Notificaciones;
using SistemaTickets.Application.Soluciones;
using SistemaTickets.Application.Tickets;
using SistemaTickets.Application.Usuarios;
using SistemaTickets.Infrastructure.Notificaciones;

namespace SistemaTickets.Api.Configuracion;

public static class RegistroServicios
{
    public static IServiceCollection AddAplicacion(this IServiceCollection servicios, IConfiguration configuracion)
    {
        servicios.AddSingleton(configuracion.GetSection("ListadoTickets").Get<OpcionesListadoTickets>() ?? new OpcionesListadoTickets());
        servicios.AddScoped<ServicioIngreso>();
        servicios.AddScoped<ServicioCatalogos>();
        servicios.AddScoped<ServicioTickets>();
        servicios.AddScoped<ServicioSoluciones>();
        servicios.AddScoped<ServicioBusquedaSoluciones>();
        servicios.AddScoped<ServicioParametros>();
        servicios.AddScoped<ServicioFavoritos>();
        servicios.AddScoped<ServicioConsultaTickets>();
        servicios.AddScoped<TraductorFiltroTickets>();
        servicios.AddScoped<MapeadorTickets>();
        return servicios;
    }

    public static IServiceCollection AddUsuarioActual(this IServiceCollection servicios)
    {
        servicios.AddHttpContextAccessor();
        servicios.AddScoped<IUsuarioActual, UsuarioActualHttp>();
        return servicios;
    }

    public static IServiceCollection AddWhisper(this IServiceCollection servicios, IConfiguration configuracion, string raiz)
    {
        var opciones = configuracion.GetSection("Whisper").Get<OpcionesWhisper>() ?? new();
        if (opciones.Hilos < 1 || opciones.TiempoLimiteSegundos is < 1 or > 86400 ||
            opciones.MaximoMinutosAudio is < 1 or > 1440 || !Enum.IsDefined(opciones.ModeloPredeterminado))
            throw new InvalidOperationException("Configuración de Whisper inválida.");

        opciones.DirectorioModelos = Path.GetFullPath(opciones.DirectorioModelos, raiz);
        servicios.AddSingleton(opciones);
        servicios.AddSingleton<IServicioTranscripcion, ServicioWhisper>();
        return servicios;
    }

    public static IServiceCollection AddCorreo(this IServiceCollection servicios, IConfiguration configuracion)
    {
        var opciones = configuracion.GetSection(OpcionesCorreo.Seccion).Get<OpcionesCorreo>() ?? new OpcionesCorreo();
        if (!opciones.Configurado)
        {
            return servicios;
        }

        servicios.AddSingleton(opciones);
        servicios.AddSingleton<IEnviadorCorreo, EnviadorCorreoAzure>();
        servicios.AddScoped<ServicioEnvioCorreos>();
        servicios.AddHostedService<EnvioDeCorreos>();
        return servicios;
    }
}