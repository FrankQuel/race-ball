# Encargo para la IA · Convertir esta PC en el servidor de Race Ball

Estás trabajando en la PC que será el **nuevo servidor dedicado de Race Ball**. Instálalo, ejecútalo y comprueba que los jugadores puedan entrar a **Global Ranking** desde el menú. Conserva el juego y su arquitectura. Ejecuta el trabajo en esta PC con las herramientas disponibles. Si falta el ejecutable, un respaldo, acceso a Tailscale o un permiso del sistema, identifica el requisito concreto y continúa con las comprobaciones independientes.

El objetivo es que **la laptop anterior pueda apagarse** y la nueva PC aloje Global Ranking y las salas privadas. La nueva PC debe seguir encendida, despierta y conectada. El dedicado corre en un proceso separado de Unity y del juego cliente.

## 1. Consigue la compilación y prepara los datos

- Usa Windows x64 y la compilación completa. Necesitas `RaceBall.exe`, `RaceBall_Data` y los demás archivos del Player. Usa la misma revisión en el servidor y en los clientes. La referencia de este encargo es la rama `feature/netcode-gameobjects`: multijugador con Netcode for GameObjects (UDP + DTLS), protocolo de red 8. No es compatible con compilaciones del protocolo 7 (`main`, `d6d3ab6`).
- Puedes reutilizar el ejecutable de un ZIP del juego de la misma revisión (protocolo 8). Genera de nuevo la configuración para clientes, porque apunta al anfitrión anterior y lleva su certificado: `server-host/New-ClientZip.ps1` lo hace.
- Si solo tienes el código, clona el repositorio privado con una cuenta autorizada, ejecuta `git lfs pull` y compila el Player Windows x86-64 con Unity `6000.6.8f1`. Si recibes la compilación completa, puedes operar el dedicado desde el ejecutable con independencia del Editor. [Repositorio de Race Ball](https://github.com/FrankQuel/race-ball)
- **Para conservar el ranking**, prepara un respaldo de `%LOCALAPPDATA%/RaceBallServer/data/` de la laptop anterior. Incluye `raceball-authority.json` y los respaldos existentes. Prueba primero con datos aislados. Para el cambio definitivo, coordina el cierre de partidas, detén el proceso anterior y copia los datos por última vez. Conserva los originales para poder volver atrás.
- **Para empezar de cero**, crea una carpeta de datos vacía en esta PC. Si falta decidir si se migra el ranking, usa datos aislados durante la prueba.

## 2. Instala y arranca el dedicado

Prepara `%LOCALAPPDATA%/RaceBallServer/` con `app/` para la compilación, `data/` para la persistencia, `server.log` para los registros y `Start-RaceBall.ps1` como lanzador repetible. Usa una ruta que pueda leer y escribir la cuenta de Windows que ejecutará el servidor.

Prepara un PFX con clave privada RSA y el certificado público correspondiente en PEM y DER. El dedicado entrega certificado y clave a Unity Transport para el cifrado DTLS; los clientes reciben solo el certificado público PEM. Puedes reutilizar el PFX anterior si está vigente y el dueño autoriza trasladarlo por un canal privado. Para generar otro, usa la exportación PKCS#12 compatible con Mono que describe el README. Obtén la huella del DER con `Get-FileHash -Algorithm SHA256`. `server-host/Install-RaceBallServer.ps1` hace todo esto: crea las carpetas, copia la compilación, genera el certificado si no existe y guarda la contraseña con DPAPI. Reserva el PFX y su contraseña para el servidor. Si se utiliza almacenamiento protegido por Windows, guarda la contraseña de nuevo en esta PC con la cuenta que ejecutará el lanzador. Usa un ingreso local enmascarado y evita incluir secretos en Git, registros o paquetes distribuidos. [Configuración del proyecto](https://github.com/FrankQuel/race-ball/blob/main/README.md)

Configura estas variables en el proceso que lanza el dedicado.

| Variable | Valor |
|---|---|
| `RACE_BALL_ENV` | `production` |
| `RACE_BALL_STORAGE` | `local`, o `remote` para guardar también en la base de datos a través de la API (`RACE_BALL_API_URL` y `RACE_BALL_API_TOKEN`) |
| `RACE_BALL_SERVER` | `1` |
| `RACE_BALL_BIND` | IP de Tailscale de esta PC (`tailscale ip -4`; el lanzador lo hace con `-Bind tailscale`) para jugadores de otras redes. `127.0.0.1` solo admite jugadores en esta misma PC |
| `RACE_BALL_PORT` | `27777` (UDP) |
| `RACE_BALL_SERVER_DATA` | Ruta absoluta de `data/` |
| `RACE_BALL_CERTIFICATE` | Ruta absoluta del PFX |
| `RACE_BALL_CERTIFICATE_PASSWORD` | Contraseña recuperada del almacenamiento protegido de esta PC |

Ejecuta el Player en segundo plano con los argumentos `-batchmode -nographics -logFile "<ruta de server.log>"`. En PowerShell puedes usar `Start-Process` con ventana oculta. Comprueba primero qué proceso tiene el puerto. Evita duplicar el servidor o detener procesos ajenos. Espera `RACE BALL AUTHORITY LISTENING on <IP>:27777 (UDP + DTLS, Netcode for GameObjects, ...)` en el registro y verifica con `Get-NetUDPEndpoint -LocalPort 27777` que el puerto pertenece a la instancia correcta. Para ofrecer LAN directa además de Tailscale, escucha en `0.0.0.0` y limita el acceso previsto en el firewall.

Deja el lanzador listo y prueba este comando para iniciar el dedicado después de reiniciar.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $env:LOCALAPPDATA 'RaceBallServer/Start-RaceBall.ps1') -Storage remote -Bind tailscale
Get-NetUDPEndpoint -LocalPort 27777
```

Con `-Storage remote`, PostgreSQL y la API deben estar encendidos antes (si la API está apagada, el dedicado guarda los resultados en una cola y los envía cuando vuelve). Con `-Storage local` no hacen falta.

Si el usuario solicita inicio automático con Windows, configura la tarea con la cuenta que puede descifrar la contraseña y verifica su activación. Informa si se ejecuta al arrancar Windows o al iniciar sesión.

## 3. Habilita el acceso desde otras redes

Inicia Tailscale en esta PC y autoriza el acceso de los jugadores previstos. Si se requiere iniciar sesión o aceptar una invitación, pide al dueño que complete esa acción.

El juego usa UDP y Tailscale Serve solo reenvía TCP, así que los jugadores se conectan **directo** a la IP de Tailscale de esta PC (el dedicado escucha en ella con `-Bind tailscale`). Windows bloquea por defecto las conexiones entrantes: crea, **una sola vez y como administrador**, la regla que admite UDP 27777 solo desde direcciones de Tailscale (`100.64.0.0/10`) y solo para el servidor instalado. Es un cambio de seguridad del sistema: si no tienes permisos de administrador, pide al dueño que lo ejecute.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\server-host\Enable-RaceBallFirewall.ps1
```

Tailscale Serve solo se usa para la API (`tailscale serve --bg --https=8443 http://127.0.0.1:5080`). Si quedó un reenvío anterior del juego por TCP, revisa `tailscale serve status` y quítalo con `tailscale serve --tcp=27778 off`.

Usa el nombre DNS de **esta nueva PC** en Tailscale y el puerto `27777`. Los jugadores autorizados necesitan conectarse a Tailscale. Un despliegue público para jugadores que solo abran el juego requiere un puerto UDP accesible públicamente. [Compartir un equipo en Tailscale](https://tailscale.com/docs/features/sharing)

## 4. Prepara el cliente que se comparte

Genera el ZIP para jugadores con `server-host/New-ClientZip.ps1 -Endpoint "DNS-DE-LA-NUEVA-PC:27777" -ApiUrl "https://DNS-DE-LA-NUEVA-PC:8443/"`. Copia la compilación y escribe `RaceBall_Data/StreamingAssets/RaceBallServer.json` con la dirección, el certificado público PEM y su huella, además de `Jugar.bat` y `LEEME.txt`. Si vas a compilar desde Unity, puedes usar `Assets/StreamingAssets/RaceBallServer.json` antes de construir el Player.

```json
{
  "endpoint": "DNS-DE-LA-NUEVA-PC:27777",
  "certificateSha256": "HUELLA_SHA256_DEL_CERTIFICADO_PUBLICO_DER",
  "certificate": "-----BEGIN CERTIFICATE-----\n...\n-----END CERTIFICATE-----\n"
}
```

Si lo escribes a mano, sustituye los marcadores por valores reales. El certificado es el `raceball-cert.pem` del servidor, nunca el PFX ni la clave. La huella es opcional y, si está, debe tener 64 caracteres hexadecimales y coincidir con ese certificado. Para una copia LAN, usa la IP LAN de esta PC y `27777` si el dedicado escucha en esa interfaz. Si el cliente insiste en usar el destino anterior, revisa `RACE_BALL_ENDPOINT`, `RACE_BALL_SERVER_CERTIFICATE` y `RACE_BALL_SERVER_SHA256`, que tienen prioridad sobre el JSON. Entrega un ZIP con la carpeta completa y la conexión ya preparada. El jugador descomprime, abre `Jugar.bat` (o `RaceBall.exe`) y entra a **Global Ranking**.

Si migras el ranking, prueba un perfil existente antes de cambiar a todos los jugadores. La autoridad conserva el historial al copiar sus datos. El cliente busca su credencial por dirección y huella, por lo que cambiar cualquiera de ellas puede generar otra identidad para ese jugador. Para conservarla, coordina con cada propietario la migración de su credencial local según `OnlineGame.Connect`. Conserva la copia original y mantén el token en el equipo del dueño. El nombre visible solo sirve como etiqueta.

## 5. Verifica y entrega

1. Confirma que el dedicado está en **PRODUCTION**, que escucha en UDP `27777` sobre la IP de Tailscale y que el registro indica que arrancó. `server-host/Get-ServerStatus.ps1` resume PostgreSQL, API, dedicado, cola hacia la API, IP de Tailscale y regla de firewall. Antes del cambio puedes probar la compilación sin tocar el servidor instalado con `server-host/Test-Netcode.ps1` (servidor aislado en UDP `27787` y tres jugadores automáticos).
2. Comprueba desde un dispositivo autorizado de otra red que llega a esta PC por Tailscale (`tailscale ping <nombre-de-esta-PC>`). Como UDP no responde a pruebas de puerto, prueba desde el Player que **Global Ranking** muestra al primer jugador en la sala.
3. Con tres clientes, revisa que el primero abre la sala, el segundo entra en la misma y el tercero inicia la carga automáticamente. Prueba también una sala privada por código.
4. Si migraste el ranking, verifica la tabla, al menos un perfil anterior y la persistencia después de reiniciar el proceso.
5. Entrega las rutas del lanzador y del ZIP, el nombre nuevo en Tailscale, los puertos, la carpeta de datos, el estado del inicio automático y las pruebas realizadas. Si solo pudiste verificar desde la propia PC, indica que falta la prueba desde otro equipo.
