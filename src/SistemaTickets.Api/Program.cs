using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using SistemaTickets.Api.Configuracion;
using SistemaTickets.Api.Middleware;
using SistemaTickets.Api.Seguridad;
using SistemaTickets.Api.TiempoReal;
using SistemaTickets.Application.Grabaciones;
using SistemaTickets.Infrastructure.Grabaciones;
using SistemaTickets.Application.Catalogos;
using SistemaTickets.Application.Tickets;
using SistemaTickets.Application.Usuarios;
using SistemaTickets.Infrastructure.Persistencia;
using SistemaTickets.Infrastructure.Seguridad;

const string politicaCors = "Frontend";

var builder = WebApplication.CreateBuilder(args);
var configuracion = builder.Configuration;
var esDesarrollo = builder.Environment.IsDevelopment();

var jwt = configuracion.GetSection(OpcionesJwt.Seccion).Get<OpcionesJwt>() ?? new OpcionesJwt();
if (string.IsNullOrEmpty(jwt.Clave))
{
    if (!esDesarrollo)
    {
        throw new InvalidOperationException("Falta la configuración Jwt:Clave.");
    }

    jwt.Clave = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
}

var cadenaConexion = configuracion.GetConnectionString("Tickets")
    ?? throw new InvalidOperationException("Falta la cadena de conexión Tickets.");

builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Type = Microsoft.OpenApi.SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
    });
    o.AddSecurityRequirement(documento => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        [new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", documento)] = [],
    });
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.Configure<OpcionesJwt>(o =>
{
    o.Clave = jwt.Clave;
    o.Emisor = jwt.Emisor;
    o.Audiencia = jwt.Audiencia;
    o.MinutosExpiracion = jwt.MinutosExpiracion;
});

builder.Services.AddSingleton<IHashContrasenas, HashContrasenasPbkdf2>();
builder.Services.AddPersistencia(cadenaConexion);
builder.Services.AddSingleton<IGeneradorToken, GeneradorTokenJwt>();
builder.Services.AddAplicacion(configuracion);
var directorioGrabaciones = configuracion["Grabaciones:Directorio"];
builder.Services.AddSingleton<IProveedorGrabaciones>(new ProveedorGrabacionesLocal(
    string.IsNullOrWhiteSpace(directorioGrabaciones) ? null :
        Path.GetFullPath(directorioGrabaciones, builder.Environment.ContentRootPath)));
builder.Services.AddWhisper(configuracion, builder.Environment.ContentRootPath);
builder.Services.AddCorreo(configuracion);
builder.Services.AddUsuarioActual();
builder.Services.AddExceptionHandler<ManejadorExcepciones>();
builder.Services.AddProblemDetails();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Emisor,
            ValidAudience = jwt.Audiencia,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Clave)),
            ClockSkew = TimeSpan.FromMinutes(1),
        };
        // El navegador no puede mandar cabeceras al abrir un WebSocket: el token viaja en la query.
        o.Events = new JwtBearerEvents
        {
            OnMessageReceived = contexto =>
            {
                var token = contexto.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && contexto.Request.Path.StartsWithSegments(TicketsHub.Ruta))
                {
                    contexto.Token = token;
                }

                return Task.CompletedTask;
            },
        };
    });
builder.Services.AddAuthorization(o => o.AgregarPoliticas());

var origenes = configuracion.GetSection("Cors:Origenes").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddPolicy(politicaCors, p =>
{
    if (esDesarrollo)
    {
        p.SetIsOriginAllowed(_ => true);
    }
    else
    {
        p.WithOrigins(origenes);
    }

    p.AllowAnyHeader().AllowAnyMethod();
}));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
await app.Services.PrepararBaseAsync(
    configuracion["UsuariosIniciales:Contrasena"],
    esDesarrollo && configuracion.GetValue<bool>("Ejemplos:CargarRegistrosDiarios"));

app.UseExceptionHandler();
app.UseHttpsRedirection();
var rutaFrontend = Path.GetFullPath(Path.Combine(
    app.Environment.ContentRootPath,
    "..", "..", "..", "tickets-frontend"));

if (esDesarrollo && Directory.Exists(rutaFrontend))
{
    using var archivosFrontend = new PhysicalFileProvider(rutaFrontend);

    app.UseWhen(
        context =>
        {
            var ruta = context.Request.Path;
            return ruta == "/" || ruta == "/index.html"
                || ruta.StartsWithSegments("/css")
                || ruta.StartsWithSegments("/js")
                || ruta.StartsWithSegments("/assets");
        },
        frontend =>
        {
            // Solo en desarrollo: una URL nueva por carga evita reutilizar JS y CSS antiguos.
            frontend.Use(async (contexto, siguiente) =>
            {
                var solicitud = contexto.Request;
                if ((solicitud.Path != "/" && solicitud.Path != "/index.html") ||
                    (!HttpMethods.IsGet(solicitud.Method) && !HttpMethods.IsHead(solicitud.Method)))
                {
                    await siguiente(contexto);
                    return;
                }

                var respuesta = contexto.Response;
                respuesta.ContentType = "text/html; charset=utf-8";
                respuesta.Headers.CacheControl = "no-store";
                if (HttpMethods.IsHead(solicitud.Method)) return;

                var html = await File.ReadAllTextAsync(
                    Path.Combine(rutaFrontend, "index.html"), contexto.RequestAborted);
                var version = Guid.NewGuid().ToString("N");
                html = Regex.Replace(html,
                    """\b(?:src|href)="(?:js|css)/[^"?#]+\.(?:js|css)(?<consulta>\?[^"#]*)?(?=["#])""",
                    m => m.Value + (m.Groups["consulta"].Success ? "&amp;" : "?") + "dev=" + version);
                await respuesta.WriteAsync(html, contexto.RequestAborted);
            });
            frontend.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = archivosFrontend,
                OnPrepareResponse = contexto =>
                    contexto.Context.Response.Headers.CacheControl = "no-store"
            });
        });

    await EjecutarApi();
}
else
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
    await EjecutarApi();
}

async Task EjecutarApi()
{
    app.UseCors(politicaCors);
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapControllers();
    app.MapHub<TicketsHub>(TicketsHub.Ruta, o => o.CloseOnAuthenticationExpiration = true);
    await app.RunAsync();
}
