# Servidor

API REST en ASP.NET Core 10 con Entity Framework Core y MySQL. Gestiona usuarios, partidas y el ranking por nivel.

## Estructura

| Carpeta | Contenido |
|---|---|
| `src/Late.Api/Controllers` | Endpoints: `AuthController`, `RunsController`, `ProgressController`, `LevelsController` |
| `src/Late.Api/Data` | `LateDbContext`, entidades y migraciones de EF Core |
| `src/Late.Api/Auth` | Creación de tokens JWT |
| `tests/Late.Api.Tests` | Pruebas de integración con xUnit contra un MySQL real (Testcontainers) |

Los contratos (DTO) están en [`../shared`](../shared) y los usa también el juego.

## Endpoints

| Método | Ruta | Cuenta | Descripción |
|---|---|---|---|
| POST | `/api/auth/register` | No | Crea la cuenta y devuelve el token |
| POST | `/api/auth/login` | No | Entra con nombre o email y devuelve el token |
| POST | `/api/runs` | Sí | Envía 1 a 100 partidas (las pendientes de SQLite). Devuelve cuántas se han guardado y el motivo de cada rechazada |
| GET | `/api/progress` | Sí | Progreso de la cuenta: último nivel desbloqueado y mejor tiempo por nivel |
| GET | `/api/levels` | No | Niveles del juego |
| GET | `/api/levels/{orden}/ranking?top=10` | No | Mejor tiempo de cada jugador ganando a la música |
| GET | `/health` | No | La API y la base de datos responden |

Detalles:

- **Contraseñas**: hash PBKDF2 con sal (`PasswordHasher` de ASP.NET Core Identity). Login y registro limitados a 10 intentos por minuto e IP.
- **Token**: JWT firmado con HMAC-SHA256, válido 30 días. Se envía como `Authorization: Bearer <token>`.
- **Reenvíos**: una partida se identifica por usuario, nivel y fecha (con milisegundos). Si el juego la reenvía, cuenta como `alreadyStored` y no se duplica.
- **Validación de partidas**: el servidor no se fía de lo que envía el juego. Rechaza la partida (no se guarda) y devuelve su posición y el motivo en `rejectedRuns`:

  | Motivo | Cuándo |
  |---|---|
  | `unknown_level` | El nivel no existe |
  | `invalid_time` | Tiempo de 0 o menos, o de más de 3600 s |
  | `future_date` | Fecha posterior a la del servidor (más de 5 minutos) |
  | `too_fast` | Menos que el mínimo del nivel (`niveles.min_seg`) |
  | `win_after_music` | Marcada como victoria, pero dura más que la canción (`niveles.musica_seg` + 1 s) |
  | `level_locked` | La cuenta no ha ganado el nivel anterior (ni antes ni en el mismo envío) |

  Los límites de cada nivel se midieron en el proyecto de Unity: `min_seg` es la distancia en línea recta de la salida a la meta entre la velocidad del nivel, con un 5 % de margen (Run0: 352,5 u a 9 u/s → 37 s; Run1: 228,4 u a 22 u/s → 9,5 s). `musica_seg` es lo que suena la canción desde el segundo en que empieza en el nivel (Run0: 278,99 s; Run1: 107,24 s). Al añadir un nivel se ponen sus límites en `LateDbContext` y se crea una migración.

## Ejecutar

Con Docker, la API y MySQL juntos: ver [`../docker`](../docker).

Sin Docker hace falta el .NET 10 SDK y un MySQL accesible:

```
cd server/src/Late.Api
dotnet user-secrets set "Jwt:Key" "<al menos 32 caracteres>"
dotnet user-secrets set "ConnectionStrings:Default" "server=localhost;port=3306;database=late;user=late;password=..."
dotnet ef database update
dotnet run
```

## Pruebas

Necesitan Docker en marcha (cada ejecución levanta un MySQL temporal):

```
cd server
dotnet test
```

Sin el SDK instalado, dentro de un contenedor:

```
docker run --rm -v "$PWD:/src" -v /var/run/docker.sock:/var/run/docker.sock \
  -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal -w /src/server \
  mcr.microsoft.com/dotnet/sdk:10.0 dotnet test
```

## Migraciones

Al cambiar las entidades:

```
dotnet ef migrations add <Nombre> --project src/Late.Api --output-dir Data/Migrations
```

En Docker se aplican solas al arrancar (`Database__MigrateOnStartup=true`).
