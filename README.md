# Late

[![Servidor](https://github.com/AntonioBernal1991/Late/actions/workflows/server.yml/badge.svg)](https://github.com/AntonioBernal1991/Late/actions/workflows/server.yml)
[![Juego](https://github.com/AntonioBernal1991/Late/actions/workflows/unity.yml/badge.svg)](https://github.com/AntonioBernal1991/Late/actions/workflows/unity.yml)

Late es un videojuego 3D para Android y PC ambientado en un mundo abstracto de laberintos. El objetivo es siempre el mismo: llegar al final del laberinto antes de que termine la música. La canción es el cronómetro y no hay reloj en pantalla.

Tiene una parte online: cuenta de jugador obligatoria, progreso guardado en la cuenta (se recupera en cualquier dispositivo) y ranking por nivel. Sin conexión se puede seguir jugando: las partidas se guardan en el móvil (SQLite) y se envían al volver la conexión.

Proyecto intermodular del CFGS Desarrollo de Aplicaciones Multiplataforma.

- **Alumno:** Antonio Bernal
- **Tutor:** Jordi Cidoncha

## Requisitos

| Para | Hace falta |
|---|---|
| Todo | Git y **Git LFS** (audio, texturas, modelos y niveles van en LFS) |
| El juego | Unity **2022.3.38f1** LTS, con el módulo *Android Build Support* para la APK |
| El servidor | **Docker** (Docker Desktop en Windows o Mac) |
| Compilar el servidor sin Docker | .NET 10 SDK (opcional) |

## Puesta en marcha

### 1. Clonar con los recursos de LFS

```
git lfs install
git clone https://github.com/AntonioBernal1991/Late.git
cd Late
git lfs pull
```

Comprobación: `git lfs fsck` debe decir `Git LFS fsck OK`, y `LateGame/Assets/Late/Audio/Music/LSD.wav` debe ocupar unos 70 MB. Si ocupa unos 130 bytes, es solo el puntero de LFS: falta el `git lfs pull` (en Unity se nota porque no suena la música y faltan texturas).

### 2. Arrancar el servidor (API + MySQL)

```
cd docker
cp .env.example .env
```

Edita `.env`: pon dos contraseñas cualesquiera para MySQL y una clave `JWT_KEY` de al menos 32 caracteres (por ejemplo, la salida de `openssl rand -base64 48`). Después:

```
docker compose up -d --build
```

Comprobación: http://localhost:5080/health responde `{"status":"ok"}` y http://localhost:5080/swagger muestra la API. La base de datos se crea sola al arrancar. Si el puerto 5080 está ocupado, cambia `API_PORT` en `.env` (y la URL del juego, ver el paso 4).

Más detalles en [`docker/README.md`](docker/README.md) y [`server/README.md`](server/README.md).

### 3. Abrir el juego

En Unity Hub: *Add › Add project from disk* y elige la carpeta `LateGame/`. La primera vez Unity importa todo (unos minutos) y descarga los paquetes, uno de ellos desde GitHub (SQLite).

Abre la escena `Assets/Late/Scenes/Main.unity` y pulsa *Play*. Lo primero es la pantalla de cuenta: crea una y juega. En el editor el juego usa el servidor de `http://localhost:5080`.

### 4. Probar en un móvil Android

El móvil tiene que llegar al servidor, y `localhost` en el móvil es el propio móvil. La URL del servidor va dentro de la build: la de `Assets/Late/Resources/LateOnlineSettings.asset` (campo *Server Url*), o la de la variable `LATE_SERVER_URL` solo para esa build.

**Opción A: servidor con HTTPS (recomendada; vale desde cualquier red).** Publica la API del paso 2 con un túnel HTTPS gratuito de Cloudflare (sin cuenta):

```
docker run -d --name late-tunnel cloudflare/cloudflared:2026.10.1 tunnel --no-autoupdate --url http://host.docker.internal:5080
docker logs late-tunnel     # busca la línea con https://<algo>.trycloudflare.com
```

Genera la APK con esa URL (Unity cerrado; en Windows, desde Git Bash):

```
LATE_SERVER_URL=https://<algo>.trycloudflare.com \
  "C:/Program Files/Unity/Hub/Editor/2022.3.38f1/Editor/Unity.exe" -batchmode -quit \
  -projectPath LateGame -executeMethod Late.EditorTools.LateBuilds.BuildAndroid -logFile build.log
```

La APK queda en `LateGame/Builds/Android/Late.apk`. Cópiala al móvil e instálala (hay que permitir instalar apps de origen desconocido). La URL del túnel cambia cada vez que se arranca: con otra URL hay que generar otra APK. El PC con Docker y el túnel tienen que estar encendidos mientras se juega.

**Opción B: misma red Wi-Fi, sin túnel.** Usa la IP del PC en la red local (en Windows, `ipconfig` › *Dirección IPv4*, por ejemplo `192.168.1.20`) y la build de desarrollo, que está configurada para permitir HTTP sin cifrar (la normal no lo permite: Insecure HTTP Option = Not Allowed):

```
LATE_SERVER_URL=http://192.168.1.20:5080 ... -executeMethod Late.EditorTools.LateBuilds.BuildAndroidDevelopment
```

Queda en `LateGame/Builds/Android/Late-dev.apk`. Si el móvil dice «sin conexión con el servidor», comprueba desde el navegador del móvil que abre `http://192.168.1.20:5080/health`. Si no abre, el cortafuegos de Windows está bloqueando el puerto 5080: permite Docker Desktop en redes privadas.

Desde el editor también están en el menú *Late › Builds* (con la URL del asset).

### 5. Pasar las pruebas

| Qué | Cómo | Cuántas |
|---|---|---|
| Servidor (xUnit, contra un MySQL real con Testcontainers) | `cd server && dotnet test`, o sin el SDK, ver [`server/README.md`](server/README.md#pruebas) | 43 |
| Juego (Unity Test Framework, modo editor) | Unity › *Window › General › Test Runner › EditMode › Run All*, o `Unity.exe -batchmode -projectPath LateGame -runTests -testPlatform EditMode -testResults resultados.xml` | 74 |
| Funcionales en un móvil real | Lista de comprobación de [`docs/pruebas-dispositivo.md`](docs/pruebas-dispositivo.md) | 12 casos |

De las pruebas del juego, las de la categoría *Online* (`LiveApiTests`, `LiveFlowTests`) usan el servidor del paso 2: si no está en marcha, se omiten. Prueban de punta a punta el juego sin conexión y al recuperarla, el inicio de sesión y la recuperación del progreso en otro dispositivo. Crean cuentas de prueba con email `@late.test`.

## Integración continua (GitHub Actions)

| Workflow | Cuándo | Qué hace |
|---|---|---|
| [`server.yml`](.github/workflows/server.yml) | En cada push o pull request que toque `server/` o `shared/` | Compila la API, pasa las pruebas contra MySQL y construye la imagen Docker |
| [`unity.yml`](.github/workflows/unity.yml) | A mano (*Actions › Juego › Run workflow*) | Pruebas del juego con GameCI y, si se marca, builds de Android y Windows |

El del juego se lanza a mano porque descarga los recursos de LFS (unos 240 MB) y la cuota gratuita de GitHub es de 1 GB al mes. Necesita la licencia de Unity en los secretos del repositorio (`UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD`; instrucciones al principio del workflow). Cada ejecución deja el resumen de las pruebas en su página y los resultados completos como artefacto.

## Estructura

| Carpeta | Contenido |
|---|---|
| `LateGame/` | Juego en Unity para Android y Windows |
| `server/` | API REST en ASP.NET Core 10 con EF Core y MySQL: cuentas, partidas, progreso y ranking |
| `shared/` | Contratos de la API, comunes al juego y al servidor (paquete local de Unity y proyecto .NET) |
| `docker/` | Contenedores de la API y la base de datos |
| `docs/` | Anteproyecto, memoria y pruebas en dispositivo |
| `.github/workflows/` | Integración continua |

Dentro del juego, el código y los recursos propios están en `LateGame/Assets/Late/`:

| Carpeta | Contenido |
|---|---|
| `Scripts` | Código del juego, un ensamblado por sistema: `Game`, `Gameplay`, `Generation`, `Data` (SQLite), `Online`, `Localization`... |
| `Editor` | Herramientas del editor: generador, horneado y optimizador de niveles, builds |
| `Tests/Editor` | Pruebas del juego |
| `Levels` | Niveles generados, horneados y optimizados para móvil |
| `Resources` | `LateOnlineSettings`: URL del servidor |
| `Scenes` | `Main` (menú y juego), `Run0` y `Run1` (niveles) |

Los recursos de terceros van en `LateGame/Assets/ThirdParty/`.

## El servidor no se fía del cliente

El juego envía cada partida (nivel, tiempo, si ganó a la música y fecha). Antes de guardarla, la API comprueba:

- que el tiempo es posible en ese nivel: no menos de lo que se tarda en línea recta de la salida a la meta a la velocidad del nivel (Run0: 37 s, Run1: 9,5 s);
- que una victoria no dura más que la canción (Run0: 279 s, Run1: 107 s, con 1 s de margen);
- que el nivel estaba desbloqueado: para Run1 hay que haber ganado Run0 (antes o en el mismo envío);
- que el nivel existe, el tiempo está entre 0 y 3600 s y la fecha no es futura.

Cada partida rechazada vuelve con su motivo. El juego no la borra sin más: la guarda aparte (tabla `rechazadas`), avisa en la pantalla de cuenta con el nivel, el tiempo y el motivo, y vuelve a cargar el progreso del servidor.

## Convención de commits

Cada commit empieza por el código de la tarea del RFTP a la que corresponde (`R01F01T01: generador de módulos y caminos`) o por `feat:`, `fix:`, `test:`, `ci:`, `docs:` o `chore:`.

## Recursos de terceros

Solo se incluyen los archivos que usa el juego, en `LateGame/Assets/ThirdParty/` (salvo TextMesh Pro, que va en su carpeta estándar).

| Recurso | Uso | Licencia |
|---|---|---|
| EYE ADVANCED (Tanuki Digital) | Ojo de la secuencia final | Asset Store, de pago: no redistribuir |
| Rust Key | Llave | Asset Store |
| SpaceSkies Free | Skyboxes de los niveles | Asset Store, gratuito |
| Progressive Trance Vol. 1 | Música de los niveles | Asset Store |
| JetBrains Mono | Fuente de la UI | SIL Open Font License |
| TextMesh Pro | Textos de la UI | Paquete de Unity |

Por las licencias de la Asset Store, el repositorio debe ser privado.
