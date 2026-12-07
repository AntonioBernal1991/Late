# Pruebas funcionales en dispositivo real

Las pruebas automáticas (`LiveFlowTests`) cubren estos casos con las piezas reales del juego contra la API. Esta lista los repite en un móvil Android de verdad, donde intervienen la red del teléfono, el ciclo de vida de la app y la pantalla táctil.

## Preparación

1. Servidor en marcha (`docker compose up -d` en `docker/`) y túnel HTTPS (README, paso 4, opción A).
2. APK generada con la URL del túnel (`LATE_SERVER_URL=... BuildAndroid`) e instalada en el móvil.
3. Para los casos de recuperación: un segundo dispositivo (otro móvil o el juego en el PC con la misma URL).

## Casos

| # | Área | Pasos | Resultado esperado |
|---|---|---|---|
| D01 | Inicio de sesión | Instalar y abrir la app por primera vez | Lo primero es la pantalla de cuenta; no se puede jugar sin entrar |
| D02 | Inicio de sesión | Crear cuenta con un nombre ya usado | Mensaje «ese nombre o email ya existe»; no entra |
| D03 | Inicio de sesión | Entrar con contraseña incorrecta | Mensaje «usuario o contraseña incorrectos» |
| D04 | Inicio de sesión | Crear cuenta nueva, cerrar la app del todo y volver a abrirla | Sigue dentro de la cuenta, sin volver a pedir la contraseña |
| D05 | Conexión | Con conexión, jugar Run0 y ganar | En la cuenta, «partidas sin enviar: 0»; aparece en el ranking de Run0 |
| D06 | Conexión | Activar el modo avión, jugar una partida | Se juega con normalidad; en la cuenta, «partidas sin enviar: 1» |
| D07 | Conexión | Con la partida pendiente, quitar el modo avión y esperar 1 minuto (o pulsar «enviar ahora») | «partidas sin enviar: 0»; la partida aparece en el ranking |
| D08 | Conexión | Cambiar de Wi-Fi a datos móviles durante el menú y pulsar «enviar ahora» | Envía sin errores |
| D09 | Conexión | Con el modo avión, intentar cerrar sesión con una partida pendiente | No cierra: avisa de que hay partidas sin enviar |
| D10 | Progreso | En el móvil, ganar Run0 (desbloquea Run1). En el segundo dispositivo, entrar con la misma cuenta | El segundo dispositivo tiene Run1 desbloqueado y el mejor tiempo de Run0 |
| D11 | Progreso | Desinstalar la app, instalarla de nuevo y entrar con la misma cuenta | Se recupera el nivel desbloqueado y los mejores tiempos |
| D12 | Progreso | En el mismo móvil, cerrar sesión y entrar con otra cuenta nueva | Empieza solo con Run0: no hereda el progreso de la otra cuenta |

## Resultados

Emulador Android de Android Studio (Medium Phone, Android 16, x86_64 con traducción ARM64), APK final contra la API en Docker publicada con el túnel HTTPS. Fecha: 07/12/2026.

| # | Resultado | Observaciones |
|---|---|---|
| D01 | Correcto | La pantalla de cuenta es lo primero; no deja pasar sin entrar |
| D02 | Correcto | «ese nombre o email ya existe» (respuesta del servidor real) |
| D03 | Correcto | «usuario o contraseña incorrectos» |
| D04 | Correcto | Tras cerrar la app del todo, abre en la portada con la sesión y el idioma guardados |
| D05-D12 | No realizables en el emulador | Exigen terminar un nivel, y el emulador ejecuta el juego (ARM) sin GPU a 1-5 FPS. Su lógica la cubren las pruebas funcionales automáticas `LiveFlowTests` (sin conexión y al recuperarla, sesión caducada, progreso en otro dispositivo, otra cuenta en el mismo móvil). Se repetirán en un móvil real para la exposición. |

Comprobación adicional: con la cuenta de prueba creada en el emulador se subió desde otro cliente una victoria en Run0. El servidor la aceptó y devolvió Run1 desbloqueado para esa cuenta.

Observación: en el menú, los números de nivel 01-05 tienen colores fijos de la escena (decoración) y no reflejan el progreso de la cuenta. El progreso se aplica al jugar: «toca y entra» empieza en Run0 y, al terminarlo, pasa a Run1 si está desbloqueado.
