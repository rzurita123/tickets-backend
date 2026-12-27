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

## Transcripción local con Whisper.net

El backend registra IServicioTranscripcion como singleton. Al invocar TranscribirAsync con un Stream WAV legible y posicionable, el servicio lee desde el inicio y deja el flujo abierto. Admite PCM mono de 16 bits a 8 o 16 kHz. Convierte en memoria a 16 kHz y devuelve texto en español, modelo, duración y tiempo de procesamiento. No guarda el audio ni la transcripción.

En Development se usa la carpeta whisper-local junto al repositorio. Para otro entorno, colocar medium-q5_0.bin y small-q5_1.bin en Modelos bajo la raíz de la API o definir Whisper__DirectorioModelos con una ruta absoluta. Los archivos son los modelos GGML multilingües de whisper.cpp. Si tienen prefijo ggml-, quitarlo. No se descargan al iniciar la API.

MediumQ5 es el valor predeterminado. Para usar SmallQ5, pasar ModeloTranscripcion.SmallQ5 al servicio o configurar Whisper__ModeloPredeterminado=SmallQ5. El cambio es explícito. Se libera el modelo anterior antes de cargar el nuevo. Se procesa un audio por vez por proceso, con tres hilos por defecto. El tiempo límite de 600 segundos comienza al obtener el turno y usa cancelación cooperativa. La duración máxima de audio es de 30 minutos. Ambos límites son configurables en la sección Whisper.

### Prueba con una grabación

Desde tickets-backend en PowerShell, indicar un WAV de voz y la carpeta de modelos. Sin estas variables se omite la prueba de inferencia en la suite habitual.

~~~powershell
$env:WHISPER_MODELOS = (Resolve-Path ../whisper-local).Path
$env:WHISPER_WAV = 'C:\ruta\llamada.wav'
dotnet test tests/SistemaTickets.Api.Tests --filter FullyQualifiedName~WhisperTests --logger "console;verbosity=detailed"
~~~

La prueba ejecuta ambos modelos e informa tiempos y cantidad de caracteres sin imprimir la conversación. No evalúa la precisión del texto.

### Probar la transcripción desde Swagger

1. Ejecutar la API desde tickets-backend con la configuración local de desarrollo y abrir http://localhost:5277/swagger.
2. En POST /api/auth/ingresar, iniciar sesión con un usuario de Ormen. Copiar el valor de token en Authorize, sin el prefijo Bearer.
3. En POST /api/transcripciones/probar, pulsar Try it out y seleccionar el archivo WAV en audio. El parámetro de consulta modelo admite MediumQ5 o SmallQ5. Vacío usa el modelo configurado.
4. Pulsar Execute. La respuesta incluye texto, modelo, idioma, duracionAudioSegundos y tiempoProcesamientoSegundos.

La solicitud multipart admite hasta 64 MiB en total. La operación espera a que termine la transcripción y no persiste el resultado. Solo está habilitada en Development.

### Listado de grabaciones locales

GET /api/grabaciones requiere un operador o administrador autenticado. En Development se consulta la carpeta recordings ubicada un nivel por encima de sistemaTickets. Para cambiarla, definir Grabaciones__Directorio con una ruta absoluta o relativa a la raíz del proyecto API.

Cada consulta devuelve hasta 15 WAV distintos por ID, ordenados por la fecha del nombre en orden descendente. Se espera el patrón [etiqueta]_interno-telefono_yyyyMMddHHmmss(id).wav, con etiqueta opcional dentro de los corchetes. La fecha se devuelve sin conversión de zona horaria. La duración se calcula desde la cabecera del archivo. No se ejecuta Whisper.

La migración MetadatosGrabaciones crea dbo.Grabaciones. Al iniciar y cada 15 segundos, el sincronizador lee las cabeceras del origen, inserta las altas y actualiza los cambios. Grabaciones__IntervaloSegundos ajusta la frecuencia. ActualizadaUtc corresponde a la última modificación registrada. El listado consulta SQL Server y asocia las transcripciones por Origen y GrabacionId. No se copian los WAV.

El historial se conserva aunque desaparezca un archivo. Para escuchar o generar texto nuevo se requiere el audio disponible. Si la sincronización falla, el listado conserva los datos y envía X-Grabaciones-Desactualizadas con valor true. Si tampoco hay historial, devuelve 503.

Para simular una llamada nueva, copiar un WAV con extensión temporal y renombrarlo con el formato indicado, una fecha reciente y un ID nuevo. Tras guardar cambios, el hub /hubs/tickets envía grabacionesCambiaron sin datos a operadores y administradores. El cliente debe volver a consultar el listado al recibir el aviso y al reconectarse.

### Reproducción de grabaciones

Con una sesión de operador o administrador, obtener un ID desde GET /api/grabaciones y usar GET /api/grabaciones/{id}/audio con la misma autorización Bearer. Swagger permite solicitar el WAV desde Try it out. Si ofrece un enlace de descarga, abrir el archivo en un reproductor local. El límite de 15 se aplica al listado, por lo que una llamada que salga de la lista puede seguir reproduciéndose si su archivo permanece disponible.

El servidor transmite audio/wav sin ejecutar Whisper. Una solicitud con Range (por ejemplo, bytes=0-43) devuelve 206 y Content-Range. Un rango fuera del archivo devuelve 416. El cliente debe enviar la autorización también en las solicitudes parciales.

### Transcribir una grabación por ID

Desde Swagger, iniciar sesión como operador o administrador y autorizar con el token. Obtener el ID con GET /api/grabaciones. En Transcripciones, ejecutar POST /api/grabaciones/{id}/transcribir sin cuerpo. El parámetro de consulta modelo es opcional. Si se omite, se usa el modelo configurado (MediumQ5 por defecto). Para usar el alternativo, enviar ?modelo=SmallQ5.

La respuesta incluye texto, modelo, idioma, duracionAudioSegundos y tiempoProcesamientoSegundos. La primera solicitud espera a Whisper y guarda el resultado en SQL Server. Las siguientes reutilizan el texto guardado aunque se solicite otro modelo. Listar o reproducir una llamada no inicia su transcripción.

### Persistencia compartida de transcripciones

La migración TranscripcionesCompartidas crea dbo.Transcripciones. Al iniciar la API, PrepararBaseAsync aplica las migraciones pendientes de SQL Server. El endpoint de prueba con archivo adjunto sigue siendo independiente y no guarda resultados.

La clave primaria combina Origen y GrabacionId. Local toma el ID entre paréntesis del nombre del archivo. Estos identificadores deben ser únicos y estables dentro del mismo origen. Evitar reutilizar un ID para otra llamada. Al incorporar 3CX, usar un origen distinto o migrar explícitamente las equivalencias verificadas.

1. GET /api/grabaciones consulta los identificadores ya guardados en una sola consulta y completa tieneTranscripcion para cada elemento.
2. GET /api/grabaciones/{id}/transcripcion consulta exclusivamente la base de datos. Devuelve 404 si aún no hay texto. Los operadores y administradores pueden consultarlo incluso si el WAV dejó de estar disponible.
3. POST /api/grabaciones/{id}/transcribir primero busca el resultado por origen e ID. Si falta, reserva la llamada para el usuario autenticado y espera el turno compartido. Un segundo POST sobre la misma llamada recibe 409 con transcribiendoPor mientras la reserva esté activa. El listado incluye transcribiendoPor y SignalR avisa al reservar y al liberar, también ante error o cancelación. Guarda el resultado con SaveChangesAsync antes de devolver reutilizada=false. Si ya existía, devuelve reutilizada=true y los datos originales, incluido el tiempo de procesamiento. Un error o texto vacío permite reintentar.

SolicitadaPorId identifica al usuario que generó el resultado. No forma parte del filtro de lectura. FechaUtc corresponde al momento de generación. La tabla guarda texto y metadatos, sin contenido de audio. Borrar un WAV no borra el texto.

El turno evita inferencias simultáneas duplicadas en una instancia de la API. No se mantiene una transacción SQL abierta durante la inferencia. Si hay varias réplicas, la clave primaria evita duplicar filas pero podrían ejecutarse inferencias redundantes. Para impedirlo entre réplicas se requiere coordinación distribuida.
