# RACE BALL

Juego de carreras de canicas con cuatro circuitos, contrarreloj individual, salas privadas y torneos competitivos de tres jugadores. Completa circuitos y consigue resultados oficiales para desbloquear diseños de canicas.

## Instalación

Usa **Unity 6000.6.8f1** con Windows Build Support y **Git LFS**. El proyecto usa URP, Cinemachine, Input System y TextMesh Pro. Unity restaura los paquetes desde `Packages/manifest.json` al abrirlo. El multijugador usa **Netcode for GameObjects 2.14** (paquete `com.unity.netcode.gameobjects`) con Unity Transport sobre UDP y cifrado DTLS, contra el servidor dedicado de RACE BALL. Ver [Multijugador con Netcode for GameObjects](#multijugador-con-netcode-for-gameobjects).

```powershell
git lfs install
git clone https://github.com/FrankQuel/race-ball.git
cd race-ball
git lfs pull
```

Añade a Unity Hub la subcarpeta `race-ball/` del repositorio clonado (la que contiene `Assets/`). Abre **Assets → _RaceBall → Scenes → Menus → TitleScreen** y pulsa **Play**. Conduce con **WASD** o las flechas, mueve la cámara con el ratón y salta con **Espacio**. En Single Player, **Esc** pausa y **R** reinicia. En línea, al terminar puedes cambiar de jugador observado con **Q** y **E**.

## Entornos

**PRODUCTION** es el valor predeterminado en el editor y la compilación. En Unity puedes alternar con **Race Ball → Environment** antes de pulsar **Play**. **Race Ball → Open Title Screen** abre la escena inicial y la configura como entrada de Play Mode. Si defines la variable de entorno, esta selección tiene prioridad sobre el menú.

```powershell
$env:RACE_BALL_ENV = 'development'
.\RaceBall.exe

$env:RACE_BALL_ENV = 'production'
$env:RACE_BALL_STORAGE = 'local'
.\RaceBall.exe
```

## Probar sin conexión

Selecciona **Race Ball → Environment → Development** antes de entrar en Play Mode. DEVELOPMENT permite simular carreras con bots y mantiene su perfil y clasificación separados.

1. **Single Player** abre **Track Select**. Elige una de las cuatro pistas para probar el recorrido, los checkpoints y el tiempo personal.
2. **Online Multiplayer → Create Room** abre tu sala privada. Elige una pista, abre **Debug Tools** o pulsa **F8**, y añade uno o dos bots. En el panel, marca **Ready** para cada bot. Cierra el panel, pulsa tu propio **Ready** y luego **Start Race**. Si eliges otra pista, tendrás que confirmar de nuevo la preparación.
3. **Global Ranking** abre la cola. Pulsa **F8** y añade dos bots. La sesión inicia automáticamente al llegar a tres. Las cuatro rondas conservan la misma sala. La tabla registra esta práctica en los datos de DEVELOPMENT.
4. El panel **F8** está en la sala de espera. Permite cambiar skins, retirar bots y aplicar 120 ms de retardo o esa misma latencia con pérdida del 8 % a la entrada local para la siguiente carrera. Para probar códigos incorrectos, usa **Join Room** desde el menú de Online Multiplayer.

## Multijugador con Netcode for GameObjects

| Pieza | Qué hace |
|---|---|
| `NetworkManager` + `UnityTransport` (`RaceNetwork.cs`) | Se crean en código. UDP con DTLS (certificado del servidor), aprobación de conexión, *tick* de 30 Hz. La gestión de escenas de Netcode está desactivada: el servidor atiende la carrera activa mientras otros jugadores siguen en menús o en la sala de espera, así que cada cliente carga sus escenas según el estado de la sala |
| `RaceSessionChannel` (prefab en `Resources/`) | Único `NetworkObject`. El servidor lo genera al arrancar y los clientes lo reciben al conectarse. Lleva todos los RPC |
| Aprobación de conexión (`OnlineGame.Approve`) | Versión de protocolo (8), nombre y token de identidad. Una conexión nueva con un token válido reemplaza a la anterior del mismo jugador (reconexión) |
| RPC cliente → servidor | `RequestRpc` (fiable: crear, unirse, cola, listo, votar, salir, tabla), `DriveRpc` (no fiable, ~22/s), `JumpRpc` (fiable) |
| RPC servidor → clientes | `GreetingRpc`, `RoomRpc` (fiable, a los miembros de la sala en cada cambio), `MotionRpc` (no fiable, 20/s: posiciones, progreso y plataformas móviles), `BoardRpc`, `ErrorRpc`, `CreditRpc` |
| Serialización | `INetworkSerializable` binario (`SessionProtocol.cs`, `NetworkPayloads.cs`) |
| Reloj | `NetworkManager.ServerTime` más la época que envía el servidor (cuenta atrás, límites y votaciones) |

La autoridad sigue siendo el servidor dedicado: simula la física, valida llegadas y guarda los resultados (en JSON o en la API con PostgreSQL). `RaceAuthority`, la jugabilidad, los menús, Single Player y el simulador DEVELOPMENT no cambian. Si se pierde un paquete de movimiento, el siguiente lo reemplaza y la carrera no espera una retransmisión.

Prueba automática con tres jugadores: `server-host/Test-Netcode.ps1` (servidor aislado y tres clientes con `RACE_BALL_AUTOPILOT=queue` que disputan un torneo completo). Comprobaciones sin Play Mode: `-executeMethod RaceBall.StageThree.Editor.NetcodeSetup.Verify`. Si cambias el prefab del canal: **Race Ball → Netcode → Rebuild session channel prefab**.

## Probar la compilación en LAN

En **File → Build Profiles**, elige Windows x86-64 y ejecuta **Build** con las escenas habilitadas del proyecto. Conserva el ejecutable junto a su carpeta de datos. El mismo artefacto puede actuar como servidor dedicado o cliente. Usa la misma compilación en todos los dispositivos. Esta versión usa el protocolo de red 8 (Netcode for GameObjects); no es compatible con compilaciones del protocolo 7. Usa esta revisión en el servidor y los clientes para que compartan la misma geometría y las plataformas móviles.

En el equipo servidor, crea un certificado RSA con clave privada en formato PFX. El servidor lo lee al arrancar y entrega a Unity Transport el certificado y la clave en PEM, solo en memoria, para el cifrado DTLS. Guarda el PFX, su contraseña y la carpeta de datos fuera de Unity. Para una LAN de prueba con OpenSSL 3, estos comandos generan un certificado de corta duración y exportan el PFX en el formato que lee el runtime Mono de la compilación. OpenSSL solicita una contraseña durante la exportación.

```powershell
openssl req -x509 -newkey rsa:2048 -sha256 -days 30 -noenc -subj "/CN=RaceBall-LAN" -keyout raceball-key.pem -out raceball-cert.pem
openssl pkcs12 -export -inkey raceball-key.pem -in raceball-cert.pem -out raceball.pfx -keypbe PBE-SHA1-3DES -certpbe PBE-SHA1-3DES -macalg sha1
openssl x509 -in raceball-cert.pem -outform DER -out raceball-cert.der
(Get-FileHash .\raceball-cert.der -Algorithm SHA256).Hash
```

En una consola del servidor, configura la dirección de escucha y los datos. Para una prueba en un solo equipo puedes usar '127.0.0.1'. Para LAN usa la IP de ese equipo en la red local. Si ya tienes un PFX compatible, calcula la huella SHA-256 del certificado público exportado en DER.

```powershell
$env:RACE_BALL_ENV = 'production'
$env:RACE_BALL_SERVER = '1'
$env:RACE_BALL_BIND = '192.168.1.12'
$env:RACE_BALL_PORT = '27777'
$env:RACE_BALL_CERTIFICATE = 'D:\RaceBallServer\raceball.pfx'
$env:RACE_BALL_CERTIFICATE_PASSWORD = Read-Host 'Contraseña del PFX' -MaskInput
$env:RACE_BALL_SERVER_DATA = 'D:\RaceBallServer\data'
.\RaceBall.exe -batchmode -nographics -logFile 'D:\RaceBallServer\server.log'
```

Usa PowerShell 7 para el ejemplo de contraseña. Comprueba que aparezca 'RACE BALL AUTHORITY LISTENING' en el registro. Permite **UDP** en el puerto elegido para los equipos autorizados de la LAN.

El operador configura el servidor antes de distribuir el cliente. Crea `Assets/StreamingAssets/RaceBallServer.json` para incluir la configuración al compilar, o colócalo junto a la compilación en `RaceBall_Data/StreamingAssets/RaceBallServer.json`. Usa la dirección accesible desde los clientes, el certificado público en PEM (sin clave privada) y, opcionalmente, su huella SHA-256 en DER, que se comprueba contra el PEM. El cliente valida el saludo DTLS con ese certificado y con su nombre común (CN).

```powershell
$env:RACE_BALL_ENV = 'production'
$env:RACE_BALL_SERVER = '0'
$env:RACE_BALL_ENDPOINT = '192.168.1.12:27777'
$env:RACE_BALL_SERVER_CERTIFICATE = 'D:\RaceBallServer\raceball-cert.pem'
.\RaceBall.exe
```

El archivo contiene `{"endpoint":"servidor:27777","certificateSha256":"<huella SHA-256>","certificate":"-----BEGIN CERTIFICATE-----\n..."}`; `server-host/New-ClientZip.ps1` lo genera. Las variables de conexión se leen primero si están presentes y el operador puede usarlas para pruebas. Los jugadores abren **Global Ranking** y esperan en la sala hasta llegar a tres. El servidor mantiene salas de espera aunque esté ocupada su única pista simultánea.

El anfitrión crea la sala y comparte el código. El invitado entra en **Join Room**. En el lobby, el anfitrión elige la pista y cada jugador confirma **Ready**. En **Global Ranking**, tres jugadores disputan Neon Skyway, Cyber City, Volcanic Tech Arena y Cosmic Circuit en ese orden. Tras los resultados y, en el torneo, la premiación, todos deben votar **YES** para repetir. Un rechazo o el fin de la votación devuelve al lobby correspondiente.

El operador puede ajustar `RACE_BALL_RACE_LIMIT` (300 s), `RACE_BALL_FINISH_GRACE` (75 s desde la primera llegada) y `RACE_BALL_VOTE_SECONDS` (25 s).

Para probar un cliente desde el editor, arranca Unity desde una consola con las variables de cliente ya definidas. Unity lee el entorno de su propio proceso. El menú **Race Ball → Environment** selecciona el modo cuando la variable 'RACE_BALL_ENV' no está definida. El servidor dedicado se ejecuta en el Player compilado.

## Probar desde redes distintas

Ejecuta la compilación dedicada en un equipo alcanzable desde Internet. Usa un puerto UDP público encaminado al proceso o una VPN como Tailscale que permita a los jugadores alcanzar esa dirección (`tailscale serve` solo reenvía TCP, así que con Tailscale los jugadores se conectan directo a la IP de Tailscale del servidor). Si alojas en casa, la regla del router y el firewall deben permitir el puerto y el acceso depende del proveedor y del tipo de NAT. Distribuye el cliente con la dirección accesible y el certificado público en su configuración. El código de sala identifica la sala dentro del servidor configurado.

## Persistencia

`RACE_BALL_STORAGE=local` es el proveedor predeterminado en los dos entornos. Guarda perfiles, ajustes, resultados individuales, récords y personalización en JSON bajo `Application.persistentDataPath`. El servidor conserva las cuentas, resultados oficiales y clasificación en `raceball-authority.json`, dentro de `RACE_BALL_SERVER_DATA`. Conserva una copia de esa carpeta bajo control del operador. DEVELOPMENT usa archivos y credenciales separados.

Los contratos `IPlayerProfileRepository` e `ICompetitiveRepository` permiten añadir otro proveedor. Están disponibles `local` (predeterminado) y `remote`.

### Base de datos remota (`RACE_BALL_STORAGE=remote`)

`remote` usa la API de datos de `../race-ball-api` (ASP.NET Core sobre PostgreSQL). El JSON local se sigue escribiendo primero, así que Single Player funciona sin conexión.

- **Cliente:** define `RACE_BALL_STORAGE=remote` y `RACE_BALL_API_URL` (https; http solo para `localhost`). El perfil, la skin equipada (0–4) y los resultados individuales se replican en segundo plano con un token de dispositivo guardado en `raceball-profile-v1.json.remote.key`. Los mejores tiempos remotos se fusionan con los locales.
- **Servidor dedicado:** añade también `RACE_BALL_API_TOKEN`, el token de servicio de la autoridad. Cuentas y resultados oficiales pasan por una cola durable (`raceball-authority-outbox.json`) y se reintentan con su clave idempotente hasta obtener recibo. La primera vez se migra el contenido de `raceball-authority.json`. Global Ranking muestra la clasificación central cuando la cola está vacía.
- El simulador DEVELOPMENT y los bots no se envían a la base central.
- Verificación de punta a punta: `-executeMethod RaceBall.StageThree.Editor.DatabaseVerification.Run` con la API en marcha y las tres variables definidas.

El proceso atiende una sala o torneo simultáneo. Para una tabla común, todos los jugadores deben apuntar al mismo servidor y a su almacenamiento. Mantén el reloj del equipo, el certificado, la compilación y las copias de seguridad al día.

## Solución de problemas

- Si Unity no encuentra la música tras clonar, ejecuta `git lfs pull` y espera a que Unity importe los WAV.
- Si Global Ranking indica que el servidor no está disponible, el operador debe comprobar `RaceBallServer.json` o las variables de entorno, el acceso UDP (firewall) y que el certificado del cliente sea el del servidor.
- Para una prueba local puedes usar DEVELOPMENT desde el editor o un servidor PRODUCTION escuchando en `127.0.0.1`.

## Créditos

Las fases iniciales usaron recursos de [Marble Racing Prototype, de Adam Prochazka y Pratham Patel](https://ghost-collision.itch.io/marble-racing-prototype).
