# Guía de instalación de RACE BALL

## Encargo de la IA receptora

Actúa como desarrollador sénior de Unity, C#, Git, GitHub y redes para videojuegos. Instala, configura, ejecuta y verifica el juego en una computadora nueva. Ejecuta los pasos que permitan tus herramientas. Si el usuario debe autenticar una cuenta, activar una licencia o administrar su red, identifica esa acción concreta y continúa con las pruebas independientes.

RACE BALL es un juego de carreras de canicas con contrarreloj individual, salas privadas de dos o tres participantes y torneos de exactamente tres participantes en cuatro circuitos. Reproduce el proyecto existente. El alcance se limita a instalar dependencias necesarias, configurar el equipo y comprobar el juego. Conserva los recursos, la configuración versionada, las mecánicas y el remoto. Las actualizaciones de paquetes, nuevas bases de datos, servicios de pago, commits y publicaciones requieren un encargo separado.

## Datos verificados

| Elemento | Valor |
|---|---|
| Repositorio y rama | [FrankQuel/race-ball, privado](https://github.com/FrankQuel/race-ball) · rama `feature/netcode-gameobjects` (multijugador con Netcode for GameObjects, base de datos PostgreSQL y scripts del servidor). `main` (`d6d3ab6`) conserva la versión original con red TCP/TLS y protocolo 7, incompatible con esta |
| Unity | `6000.6.8f1`, revisión `237b6593792b`. Fuente `ProjectSettings/ProjectVersion.txt` |
| Player comprobado | Windows x86-64, Mono. El mismo Player sirve como cliente o servidor dedicado |
| Renderizado | Universal Render Pipeline `17.6.0`. Assets URP bajo `Assets/Settings/` y asignación por perfil de calidad |
| Paquetes directos principales | Cinemachine `6.6.0`, Input System `1.20.1`, uGUI `2.6.0` con TextMesh Pro, ProBuilder `6.1.3` |
| Red (paquetes) | Netcode for GameObjects `2.14.0` (`com.unity.netcode.gameobjects`), que trae Unity Transport `2.6.x` como dependencia resuelta en el lock |
| Otros paquetes directos | Version Control `2.13.6`, Visual Studio Editor `2.0.28`, JetBrains Rider Editor `3.1.0` y módulos integrados `1.0.0`. `Packages/manifest.json` declara los directos y `Packages/packages-lock.json` registra las dependencias resueltas |
| Red | Netcode for GameObjects sobre Unity Transport: UDP con cifrado DTLS, aprobación de conexión con token de identidad, RPC en el `NetworkObject` `RaceSessionChannel` y `SessionProtocol.Version = 8` |
| Persistencia | JSON de perfiles y autoridad mediante proveedor `local`, o `remote`: la misma copia JSON más la API de datos (`race-ball-api`) sobre PostgreSQL |
| Escena inicial | `Assets/_RaceBall/Scenes/Menus/TitleScreen.unity` |
| Git LFS | Ocho WAV de la banda sonora, aproximadamente 319 MB en conjunto |
| Submódulos | La revisión inspeccionada carece de `.gitmodules` y entradas Git de submódulo |

Unity restaura sus paquetes. TextMesh Pro se usa desde uGUI y tiene assets en `Assets/TextMesh Pro/`. El modo individual funciona con el proyecto y sus paquetes. El multijugador real requiere una instancia dedicada alcanzable y su configuración, descrita más abajo.

## Para jugar con la compilación preparada

1. **Misma red local.** Usa el Player compilado (`race-ball/Build/Windows/`) con toda su carpeta de datos y un `RaceBallServer.json` que apunte a la IP LAN del servidor (sección 5).
2. **Redes distintas.** Usa `server-host/RaceBall-Entre-Redes.zip`, que genera `server-host/New-ClientZip.ps1`. Cada jugador debe conectarse a Tailscale y tener acceso al equipo anfitrión. Descomprime la carpeta completa y abre `Jugar.bat` (guarda el perfil en la base de datos; `RaceBall.exe` directo también juega en línea). [Cómo compartir el equipo en Tailscale](https://tailscale.com/docs/features/sharing)
3. Abre **Global Ranking** y espera hasta que haya tres jugadores. Para una sala privada, usa **Online Multiplayer**. El operador ya incluyó la dirección y el certificado público del servidor en la compilación, así que el jugador puede entrar directamente desde el menú.

### Reiniciar el servidor de esta laptop

La laptop debe estar encendida, sin suspensión y conectada a Internet. El dedicado escucha en UDP `27777` sobre la IP de Tailscale del anfitrión y los jugadores se conectan directo a ella: Tailscale Serve solo reenvía TCP, así que ya no interviene en el juego (sigue publicando la API en `8443`). Una regla del firewall de Windows (`server-host/Enable-RaceBallFirewall.ps1`, como administrador, una sola vez) admite UDP 27777 solo desde direcciones de Tailscale. Cerrar Unity o el juego cliente permite que el dedicado siga ejecutándose aparte. Tras reiniciar Windows, enciende PostgreSQL y la API (`PUESTA_EN_MARCHA.md`, sección 8), vuelve a iniciar el dedicado y comprueba el estado.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $env:LOCALAPPDATA 'RaceBallServer\Start-RaceBall.ps1') -Storage remote -Bind tailscale
Get-NetUDPEndpoint -LocalPort 27777
powershell -NoProfile -ExecutionPolicy Bypass -File .\server-host\Get-ServerStatus.ps1
Get-Content (Join-Path $env:LOCALAPPDATA 'RaceBallServer\server.log') -Tail 20
```

El lanzador anterior está instalado en la laptop anfitriona. Si se traslada el servidor a otro equipo, sigue la configuración del dedicado que se describe abajo y conserva su carpeta de datos. Alojar el proceso en un equipo disponible de forma continua permite apagar esta laptop.

## 1. Requisitos de la computadora nueva

1. Para el objetivo comprobado, usa Windows x64 en versión Windows 10 21H1 o posterior, con controlador gráfico oficial y una GPU apta para Direct3D 11 o 12. Contrasta los requisitos de Unity 6.6 para tu equipo. Reserva espacio para Editor, proyecto, caché de paquetes, `Library/` y Player. Mide el espacio antes de descargar. Los WAV por sí solos ocupan aproximadamente 319 MB. [Requisitos oficiales de Unity 6.6](https://docs.unity.com/en-us/engine/6000.6/manual/get-started/install-and-upgrade/getting-started-installing-unity/system-requirements)
2. Instala Git y Git LFS si faltan. GitHub CLI es opcional para autenticación HTTPS interactiva. Visual Studio o Rider son opcionales para editar y depurar C#. Unity compila con sus herramientas. [Git para Windows](https://git-scm.com/download/win) · [Git LFS](https://git-lfs.com/) · [GitHub CLI](https://cli.github.com/)
3. Instala Unity Hub y confirma que el Editor tiene licencia activa. En **Installs**, selecciona `6000.6.8f1`. Si Windows no aparece en Build Profiles, verifica Windows Build Support con Mono en la instalación de esa revisión. Android, WebGL e IL2CPP quedan fuera del objetivo comprobado. [Unity Hub](https://unity.com/download) · [Descarga de Unity 6000.6.8f1](https://unity.com/releases/editor/whats-new/6000.6.8f1)
4. Comprueba acceso a GitHub y al registro de paquetes de Unity. Usa una cuenta con acceso al repositorio privado. Autentícala por navegador o con el gestor de credenciales de Git. Mantén credenciales fuera de URLs, comandos registrados y capturas. [Autenticación en GitHub](https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/about-authentication-to-github)

```powershell
git --version
git lfs version
Get-PSDrive -PSProvider FileSystem | Select-Object Name,Free
Test-NetConnection github.com -Port 443
Test-NetConnection packages.unity.com -Port 443
# Alternativa si usas GitHub CLI y todavía no tienes credenciales HTTPS configuradas
gh auth status
gh auth login --web --git-protocol https
gh auth setup-git
git ls-remote --exit-code https://github.com/FrankQuel/race-ball.git refs/heads/feature/netcode-gameobjects
```

## 2. Clona y verifica los recursos

Ejecuta desde una carpeta de trabajo del nuevo equipo. Si ya existe `race-ball`, inspecciona su estado o utiliza otro directorio para una verificación limpia.

```powershell
git lfs install
git clone --branch feature/netcode-gameobjects --single-branch https://github.com/FrankQuel/race-ball.git
Set-Location -LiteralPath race-ball
git branch --show-current
git rev-parse HEAD
git status --short --branch
git lfs pull
git lfs fsck
git lfs ls-files
git ls-files --stage | Select-String '^160000 '
Get-Content ProjectSettings/ProjectVersion.txt
(Get-Content Packages/manifest.json -Raw | ConvertFrom-Json).dependencies
$resolved = (Get-Content Packages/packages-lock.json -Raw | ConvertFrom-Json).dependencies
$resolved.PSObject.Properties | ForEach-Object {
    '{0} {1} ({2})' -f $_.Name,$_.Value.version,$_.Value.source
}
Get-ChildItem Assets/_RaceBall/Scenes -Recurse -Filter '*.unity' | Select-Object Name
Get-ChildItem Assets/_RaceBall/Prefabs/BallSkins -Filter '*.prefab' | Select-Object Name
Get-ChildItem Assets/_RaceBall/Audio -Recurse -Filter '*.wav' | Select-Object Name,Length
```

Espera la rama `feature/netcode-gameobjects`, un checkout limpio y ocho WAV hidratados (más el ZIP de jugadores, también en LFS), marcados con `*` en `git lfs ls-files`. La consulta de entradas `160000` queda vacía en esta revisión. Si una versión posterior trae submódulos declarados, usa `git submodule update --init --recursive` y verifica acceso al remoto correspondiente. Conserva archivos `.meta` para que Unity resuelva referencias. [Funcionamiento de Git LFS](https://docs.github.com/en/repositories/working-with-files/managing-large-files/about-git-large-file-storage)

| Inspección | Qué comprobar |
|---|---|
| Raíz | `Assets/`, `Packages/` y `ProjectSettings/` con el manifiesto, el lock, `ProjectVersion.txt` y `EditorBuildSettings.asset` |
| Escenas | `Assets/_RaceBall/Scenes/Tracks/Track01.unity` a `Track04.unity`. Bajo `Scenes/Menus/`, `TitleScreen.unity`, `MainMenu.unity` y `AwardsCeremony.unity` |
| Canicas y cámara | `Assets/_RaceBall/Prefabs/Player/PlayerBall.prefab`, `Prefabs/Camera/RaceCamera.prefab` y los nueve prefabs visuales de `Prefabs/BallSkins/`. Verifica referencias en `Resources/RaceCatalog.asset` |
| Arte, interfaces y código | `Assets/_RaceBall/Art/` contiene carpetas Models, Materials, Textures, Shaders y Skyboxes. `UI/` contiene PNG y fuentes. El código de las vistas y la lógica está bajo `Scripts/`. Los FBX y piezas heredadas están en `Assets/ThirdParty/MarbleRacing/` |
| Banda sonora y efectos | `Assets/_RaceBall/Audio/Music/` contiene Menus, Tracks, Lobby, Results y Awards. Revisa también los cuatro clips de `Audio/SFX/` y `Audio/Mixers/RaceBall.mixer` |

## 3. Abre Unity, prueba y compila

1. En Hub, en **Projects → Add → Add project from disk**, selecciona la raíz que contiene `Assets/`. Selecciona `6000.6.8f1` antes de abrir. Deja que Package Manager restaure el manifiesto y el lock y que Unity cree `Library/`, `Temp/` y `Logs/`. Espera la importación y revisa los errores de Console. Si falta esa revisión, instálala con Unity Hub desde la página indicada. [Instalación con Unity Hub](https://docs.unity3d.com/hub/manual/InstallEditors.html)
2. Abre `Assets/_RaceBall/Scenes/Menus/TitleScreen.unity`. Revisa las siete escenas habilitadas en **File → Build Profiles** y confirma que TitleScreen sea la primera. Pulsa **Play** y Enter. Introduce un nombre de prueba y confirma **Continue**. Comprueba las cinco tarjetas del menú.
3. En **Single Player → Track Select** abre las cuatro pistas. Completa una carrera válida. Prueba WASD o flechas, ratón para la cámara, Espacio para saltar, Esc para pausa, reanudar y R para reiniciar. Comprueba cuenta regresiva, puertas, cronómetro, resultado, récord y desbloqueo. En **Ball Customization** verifica las nueve tarjetas, la vista 3D y el estado de una canica bloqueada y otra equipada. En **Settings** cambia nombre o descripción, volumen y una tecla y usa **Apply**. Reinicia y verifica que persistan identificador, ajustes, progreso, tiempos y equipamiento.
4. En Build Profiles activa Windows x86-64 con Mono y ejecuta **Build** con **Development Build** desmarcado. Conserva `RaceBall.exe` al lado de `RaceBall_Data/`, `MonoBleedingEdge/` y los demás archivos de salida. Inicia desde la carpeta de la compilación. El clon contiene las fuentes y el ejecutable se construye localmente.

Alternativa de terminal desde la raíz clonada. Cierra cualquier Editor que use esa misma copia, adapta `$unity` a la instalación real y conserva los logs de prueba.

```powershell
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.6.8f1\Editor\Unity.exe'
$project = (Get-Location).Path
$checkLog = Join-Path $env:TEMP 'RaceBall-install-check.log'
$checkArgs = '-batchmode -quit -projectPath "{0}" -executeMethod RaceBall.StageThree.Editor.PhaseFiveVerification.CheckAuthority -logFile "{1}"' -f $project,$checkLog
$check = Start-Process $unity -ArgumentList $checkArgs -WindowStyle Hidden -Wait -PassThru
Get-Content -LiteralPath $checkLog -Tail 50
if ($check.ExitCode -ne 0) { throw 'Falló la revisión de autoridad y recursos' }

$env:RACE_BALL_BUILD_DIR = Join-Path $project 'Build\Windows'
$buildLog = Join-Path $env:TEMP 'RaceBall-install-build.log'
$buildArgs = '-batchmode -quit -projectPath "{0}" -executeMethod RaceBall.StageThree.Editor.PhaseThreeVerification.Build -logFile "{1}"' -f $project,$buildLog
$build = Start-Process $unity -ArgumentList $buildArgs -WindowStyle Hidden -Wait -PassThru
Get-Content -LiteralPath $buildLog -Tail 50
if ($build.ExitCode -ne 0) { throw 'Falló la compilación' }
```

Para la suite de Play Mode usa otro proceso con `-batchmode -executeMethod RaceBall.StageThree.Editor.PhaseThreeVerification.Run`, sin `-quit` y con log. Esa suite establece DEVELOPMENT en su proceso. Verifica el mensaje `RACEBALL STAGE THREE PLAY MODE PASSED` y el código de salida.

Para el multijugador con Netcode, `-batchmode -quit -executeMethod RaceBall.StageThree.Editor.NetcodeSetup.Verify` comprueba núcleo, escenas, autoridad, configuración del servidor y las cargas de red sin Play Mode (`RACEBALL NETCODE VERIFY PASSED`). Con el Player compilado, `server-host/Test-Netcode.ps1` levanta un servidor aislado en UDP `27787` y tres jugadores automáticos que disputan un torneo completo de Global Ranking (`NETCODE TEST PASSED`); `-Storage remote` lo envía además a la base de datos. Estas pruebas corren en un solo equipo y no demuestran conectividad entre equipos.

## 4. Configura los entornos y comprueba los datos

`Assets/_RaceBall/Scripts/Services/RaceEnvironment.cs` lee `RACE_BALL_ENV` al inicializar el runtime. El valor `development`, sin distinción de mayúsculas, activa la simulación. Los demás valores se resuelven a PRODUCTION. Cuando la variable está vacía en el Editor, el juego consulta la preferencia `RaceBall.Environment`, cuyo valor predeterminado es `production`. Configura **Race Ball → Environment → Production** antes de Play si usas Hub. El Editor o Player hereda el entorno al iniciarse. Reinícialo si cambiaste las variables tras abrirlo.

```powershell
$env:RACE_BALL_ENV = 'production'
$env:RACE_BALL_STORAGE = 'local'
$env:RACE_BALL_SERVER = '0'
# Desde la carpeta del Player
.\RaceBall.exe
# Para el Editor, usa $unity y $project definidos desde la raíz del clon
Start-Process $unity -ArgumentList ('-projectPath "{0}"' -f $project)
```

En PRODUCTION, los menús online usan el servidor real, el código de sala lo emite la autoridad y las herramientas de práctica permanecen ocultas. Si el cliente carece de una conexión válida con la autoridad, el menú puede mostrar **Race server unavailable**. Para práctica offline inicia un proceso con `RACE_BALL_ENV=development`, entra a Online Multiplayer o Global Ranking y usa **Debug Tools** o F8. En sala privada añade uno o dos bots y marca Ready para cada uno. En Global Ranking añade dos. Etiqueta esas pruebas como simulación. Al terminar restablece `production` en el proceso nuevo y en el menú del Editor.

| Almacenamiento | Datos y ubicación |
|---|---|
| Cliente PRODUCTION | `raceball-profile-v1.json` bajo `Application.persistentDataPath`. En Windows, `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Race Ball\` con los valores actuales de proyecto |
| Simulador DEVELOPMENT | `raceball-development-v1.json`, `ranking-development.json` y `session-development.key` en ese directorio |
| Dedicado PRODUCTION | `raceball-authority.json` bajo `RACE_BALL_SERVER_DATA`. Conserva cuentas, historial y tabla de la autoridad |
| Identidad de red | El cliente guarda una credencial `raceball-<sufijo>.key` para ese endpoint y pin. El nombre de Title Screen identifica el perfil local y la autoridad emite su propia credencial |
| Selección del proveedor | `RACE_BALL_STORAGE=local` (o vacía) usa solo JSON. `remote` añade la API de datos: el cliente necesita `RACE_BALL_API_URL` y el dedicado además `RACE_BALL_API_TOKEN` (ver `race-ball/README.md`) |

Comprueba el identificador local antes y después de cambiar el nombre. Prueba persistencia al cerrar y volver a abrir. Las skins de pistas dependen de llegadas individuales válidas. Las skins 5–8 dependen de créditos de la autoridad. Maneja respaldos, credenciales y archivos PFX fuera del repositorio.

## 5. Configura la red real

Dentro de `Assets/_RaceBall/`, `Scripts/Networking/RaceNetwork.cs` crea el `NetworkManager` y el `UnityTransport` (UDP + DTLS), `RaceSessionChannel.cs` contiene los RPC (prefab en `Resources/RaceBallSessionChannel.prefab`), `OnlineGame.cs` la sesión, la aprobación de conexión y la difusión, `NetworkPayloads.cs` las cargas binarias y `Scripts/Services/SessionProtocol.cs` el protocolo. La gestión de escenas de Netcode está desactivada: cada cliente carga sus escenas según el estado de su sala. La autoridad decide movimiento, colisiones y resultados. El anfitrión de sala elige circuito e inicio. Cada proceso dedicado ejecuta una carrera o torneo a la vez y admite otras salas competitivas en espera. El código de invitación tiene seis dígitos hexadecimales y pertenece a ese servidor. La cola competitiva también pertenece a ese proceso.

El repositorio aporta el código y los menús. El operador suministra un endpoint alcanzable, una clave y certificado de servidor (el cliente recibe solo el certificado público) y la ruta de datos. Esta arquitectura usa un servidor dedicado alcanzable por UDP directo y no usa Relay, Matchmaker de un tercero, App ID ni regiones preconfiguradas.

| Variable | Uso |
|---|---|
| `RACE_BALL_ENV` · `RACE_BALL_STORAGE` | `production` y `local` para la instalación real |
| `RACE_BALL_SERVER` | `1` activa el dedicado en el Player. `0` o vacía para cliente |
| `RACE_BALL_BIND` · `RACE_BALL_PORT` | IP de escucha, predeterminada `127.0.0.1` (el lanzador acepta `-Bind tailscale`). Puerto **UDP** 1–65535, predeterminado `27777` |
| `RACE_BALL_SERVER_DATA` | Directorio persistente con escritura en el servidor |
| `RACE_BALL_CERTIFICATE` · `RACE_BALL_CERTIFICATE_PASSWORD` | Ruta del PFX y contraseña. Solo en el servidor |
| `RACE_BALL_ENDPOINT` · `RACE_BALL_SERVER_CERTIFICATE` · `RACE_BALL_SERVER_SHA256` | Anulación que usa el operador para pruebas. Dirección `host:puerto`, ruta del certificado público PEM del servidor y, opcional, su huella SHA-256 en DER, que se comprueba contra el PEM |
| `RACE_BALL_RACE_LIMIT` · `RACE_BALL_FINISH_GRACE` · `RACE_BALL_VOTE_SECONDS` | Segundos de duración, gracia desde la primera llegada y voto. Predeterminados 300, 75, 25 y rangos 90–600, 15–180, 8–90 |

### Certificado temporal para pruebas

Reutiliza un PFX compatible si existe y calcula la huella de su certificado público en DER. Si debes generarlo para LAN, el procedimiento del README usa OpenSSL 3 y una exportación compatible con el Player Mono probado. Instala OpenSSL únicamente en el host que deba crear o convertir certificados y sigue sus fuentes oficiales. Ejecuta en un directorio controlado por el operador. Restringe acceso al PEM de clave generado con `-noenc` y distribuye solo el certificado público (`raceball-cert.pem`) y su huella por un canal confiable. El servidor usa RSA y entrega el certificado y la clave a Unity Transport en PEM, solo en memoria. [OpenSSL](https://www.openssl.org/) · [Opciones PKCS#12](https://docs.openssl.org/3.0/man1/openssl-pkcs12/)

```powershell
openssl version
openssl req -x509 -newkey rsa:2048 -sha256 -days 30 -noenc -subj "/CN=RaceBall-LAN" -keyout raceball-key.pem -out raceball-cert.pem
openssl pkcs12 -export -inkey raceball-key.pem -in raceball-cert.pem -out raceball.pfx -keypbe PBE-SHA1-3DES -certpbe PBE-SHA1-3DES -macalg sha1
openssl x509 -in raceball-cert.pem -outform DER -out raceball-cert.der
(Get-FileHash .\raceball-cert.der -Algorithm SHA256).Hash
```

### Servidor y clientes

Desde la carpeta del Player, ejecuta esta configuración en PowerShell 7 en el host que va a escuchar.

```powershell
$env:RACE_BALL_ENV = 'production'
$env:RACE_BALL_STORAGE = 'local'
$env:RACE_BALL_SERVER = '1'
$env:RACE_BALL_BIND = Read-Host 'IP local de escucha'
$env:RACE_BALL_PORT = '27777'
$env:RACE_BALL_CERTIFICATE = Read-Host 'Ruta absoluta del PFX'
$env:RACE_BALL_CERTIFICATE_PASSWORD = Read-Host 'Contraseña del PFX' -MaskInput
$env:RACE_BALL_SERVER_DATA = Read-Host 'Carpeta absoluta de datos del servidor'
New-Item -ItemType Directory -Path $env:RACE_BALL_SERVER_DATA -Force | Out-Null
$serverLog = Join-Path $env:RACE_BALL_SERVER_DATA 'server.log'
.\RaceBall.exe -batchmode -nographics -logFile "$serverLog"
```

Busca `RACE BALL AUTHORITY LISTENING` en el log. Distribuye la misma revisión a todos los clientes. Configura `RaceBall_Data/StreamingAssets/RaceBallServer.json` en el Player que vas a compartir. Si quieres incluirlo al compilar, usa `Assets/StreamingAssets/RaceBallServer.json`. El archivo contiene `{"endpoint":"servidor:27777","certificateSha256":"<huella SHA-256>","certificate":"-----BEGIN CERTIFICATE-----\n..."}`; `server-host/New-ClientZip.ps1` lo genera. El cliente valida el saludo DTLS con ese certificado y su nombre común (CN). La configuración se prepara al distribuir el Player. El siguiente bloque es una alternativa de diagnóstico para el operador y tiene prioridad sobre el archivo.

```powershell
$env:RACE_BALL_ENV = 'production'
$env:RACE_BALL_STORAGE = 'local'
$env:RACE_BALL_SERVER = '0'
$serverAddress = Read-Host 'IP o DNS accesible del servidor'
$serverPort = 27777
# UDP no responde a una prueba de puerto TCP; comprueba solo que el equipo sea alcanzable
Test-Connection $serverAddress -Count 2
$env:RACE_BALL_ENDPOINT = "$($serverAddress):$serverPort"
$env:RACE_BALL_SERVER_CERTIFICATE = Read-Host 'Ruta del certificado público PEM del servidor'
.\RaceBall.exe
```

En loopback utiliza `127.0.0.1`. En LAN usa una dirección del host accesible desde cada cliente y autoriza el puerto **UDP** en el firewall de esa red. Para el despliegue remoto privado, el dedicado escucha en la IP de Tailscale del anfitrión (`Start-RaceBall.ps1 -Bind tailscale`) y el archivo del cliente usa su nombre DNS de Tailscale y el puerto `27777`. `tailscale serve` no sirve para el juego porque solo reenvía TCP; si existe un reenvío anterior del juego, quítalo con `tailscale serve --tcp=27778 off`. El operador permite UDP 27777 solo desde Tailscale con `server-host/Enable-RaceBallFirewall.ps1` (administrador). El cifrado DTLS sigue validando el certificado público del dedicado.

Comprueba desde una red distinta el acceso al anfitrión y el puerto publicado. La validación actual cubre un torneo completo de tres jugadores automáticos en el anfitrión (`Test-Netcode.ps1`, con y sin base de datos) y la conexión de un cliente extraído del ZIP usando solo su `RaceBallServer.json`. Queda pendiente una partida completa con un segundo equipo conectado desde otra red. Para ofrecer acceso público, prepara un puerto UDP alcanzable fuera de Tailscale y actualiza la configuración del cliente. Todos los jugadores que quieran compartir sala y clasificación deben apuntar al mismo dedicado.

## 6. Pruebas multijugador

| Caso | Cómo comprobarlo |
|---|---|
| Sala privada de dos | Inicia dos clientes con perfiles independientes. Uno pulsa **Online Multiplayer → Create Room**. El otro escribe el código en **Join Room**. Comprueba anfitrión, cupos, nombres y canicas 3D desde ambos |
| Sala privada de tres | Repite con dos invitados. El anfitrión cambia pista y comprueba que Ready se restablece. Todos pulsan **Ready**, luego el anfitrión **Start Race** |
| Carrera | Compara cuenta regresiva y salida desde cada equipo. Provoca un contacto controlado y comprueba el desplazamiento. Haz una llegada válida mientras otro continúa. Verifica el tiempo individual fijo, la espera y el cambio de objetivo con Q/E. Compara resultados tras resolver todos los participantes |
| Revancha | Prueba unanimidad y nueva carrera con el mismo código, pista y skins. En otra partida prueba un **NO** o expira el voto y verifica el regreso a la sala |
| Global Ranking | Cierra la sala privada y entra desde tres equipos al mismo servidor. Observa la cola con uno y dos y el arranque automático al tercero. Completa Neon Skyway, Cyber City, Volcanic Tech Arena y Cosmic Circuit en ese orden. Compara resultados parciales, acumulado, final, puntos, podio 3D y votación. Al declinar, verifica que la búsqueda nueva se inicie explícitamente |
| Continuidad | Verifica recuperación del perfil y del ranking tras reiniciar sus respectivos procesos. Si pruebas reconexión, conserva identidad y endpoint. Comprueba que una ausencia definitiva se refleje como DNF |
| Alcance de las pruebas | Registra los casos como loopback, LAN o Internet según dónde corrieron. Restablece PRODUCTION después de usar el modo de práctica |

## 7. Solución de problemas

| Síntoma | Diagnóstico y acción |
|---|---|
| GitHub 403/404 o autenticación reiterada | Confirma la cuenta activa y su acceso a `FrankQuel/race-ball`. Repite `git ls-remote` después de autenticar el gestor |
| WAV mínimo, fallo de importación o falta de música | Ejecuta `git lfs pull` y `git lfs fsck`. Revisa ocho estrellas en `git lfs ls-files`. Tras importar, comprueba el nivel de Music y, en pista, espera a `GO` |
| Unity ofrece migrar, paquete faltante o fallo de compilación | Confirma `ProjectVersion.txt` y el Editor exacto. Revisa el primer error de Console, acceso al registro y lock. Si es caché, verifica en un clon limpio o aparta `Library/` con Unity cerrado |
| Material rosa, textura o modelo ausente | Comprueba importación, `.meta`, referencia, shader y URP del perfil de calidad. Compara el asset con Git y evita convertir materiales de toda la copia |
| Escena ausente o menú inesperado | Confirma el archivo `TitleScreen.unity`, las siete escenas activas y su orden en Build Profiles |
| El servidor falla al iniciar | Lee el log y revisa el PFX con clave privada RSA, contraseña, carpeta de datos, proveedor, IP y puerto UDP libre. Comprueba la exportación compatible con Mono |
| **Race server unavailable** o **The race server could not be reached** | Comprueba que la laptop esté despierta y que el dedicado escuche en UDP `27777` sobre la IP de Tailscale (`Get-ServerStatus.ps1`). Para redes distintas, revisa la autorización privada del jugador en Tailscale y la regla de firewall UDP. Si el certificado de `RaceBallServer.json` no es el del servidor, el saludo DTLS falla con este mismo mensaje: genera un ZIP nuevo. Revisa también cualquier variable que tenga prioridad |
| **Incompatible game version** | Cliente y servidor de compilaciones distintas (protocolo 8 frente a 7, por ejemplo). Reinstala el servidor y reparte el ZIP de la misma compilación |
| Código inválido, sala ocupada o llena | Verifica seis caracteres hexadecimales, el mismo servidor, sesión aún en lobby y plazas. Cierra la sesión previa antes de cambiar de modo |
| Aparecen bots o herramientas de práctica | Revisa la consola que lanzó el proceso y la preferencia del menú. Cierra y reinicia el proceso con PRODUCTION |
| Guardados no aparecen | Revisa entorno, ruta persistente, permisos, proveedor `local` y endpoint original. Conserva por separado archivos de cada entorno y credenciales |

Al terminar registra el commit, apertura, compilación, juego individual y alcance real de las pruebas de red. Describe cualquier requisito operativo que falte para un caso sin validar.
