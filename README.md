# Sistema de tickets

Backend del sistema de tickets: API REST en ASP.NET Core.

## Estructura

```
SistemaTickets.sln
src/
  SistemaTickets.Domain/          entidades y reglas del dominio
  SistemaTickets.Application/     casos de uso; depende de Domain
  SistemaTickets.Infrastructure/  persistencia e integraciones; depende de Application
  SistemaTickets.Api/             controladores, seguridad y frontend; depende de Application e Infrastructure
tests/
  SistemaTickets.Domain.Tests/
  SistemaTickets.Application.Tests/
  SistemaTickets.Api.Tests/
```

## Requisitos

- .NET SDK 10
- SQL Server LocalDB
- `dotnet tool install --global dotnet-ef`

## Base de datos

En desarrollo usa LocalDB (base `SistemaTickets`). Al arrancar, la Api aplica las migraciones y carga los datos iniciales si la base está vacía.

Los perfiles de inicio `http` y `https` también cargan los registros diarios de ejemplo en desarrollo, incluso si la base ya tiene tickets. Se registran como tickets privados, visibles para el personal de ORMEN. La referencia en la actividad de cada ticket evita duplicados al reiniciar.

```bash
dotnet ef migrations add <Nombre> -p src/SistemaTickets.Infrastructure -s src/SistemaTickets.Api -o Persistencia/Migraciones
dotnet ef database drop -p src/SistemaTickets.Infrastructure -s src/SistemaTickets.Api
```

## Correo

Los avisos se guardan en la base y, si está configurado el envío, salen por correo con Azure Communication Services cada 15 segundos. Sin configuración quedan sólo en la base. No se envía a casillas de ejemplo (`.example`, `.test`, etc.) ni avisos de más de 24 horas.

- `Correo__Remitente`: dirección del dominio conectado al recurso, por ejemplo `DoNotReply@<dominio>.azurecomm.net`.
- `Correo__Endpoint`: `https://<recurso>.communication.azure.com`, con la identidad administrada de la Api (o la sesión de `az login` en desarrollo) como colaboradora del recurso.
- `Correo__CadenaConexion`: alternativa al endpoint, con la cadena de conexión del recurso.
- `Correo__UrlSitio`: dirección del frontend, por ejemplo `https://tickets-frontend-develop.<cuenta>.workers.dev`. Con ella el correo lleva el logo y un botón al ticket.
- `Correo__Copias__0`, `Correo__Copias__1`, …: casillas que reciben una copia de cada aviso a un cliente, aunque su casilla sea de ejemplo.

## Uso

```bash
dotnet build
dotnet test
dotnet run --project src/SistemaTickets.Api
```

Cloná `tickets-frontend` y `tickets-backend` en la misma carpeta. Con el perfil
`http` de `SistemaTickets.Api`, la interfaz se abre en `http://localhost:5277/`
y se sirve directamente desde `tickets-frontend`. Esto aplica solo en
desarrollo: los despliegues no incluyen el frontend, que se publica aparte.
