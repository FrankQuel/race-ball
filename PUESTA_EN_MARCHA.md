# Puesta en marcha de RACE BALL en una PC nueva

Esta guía explica, paso a paso, cómo descargar el repositorio y dejar funcionando **todo el sistema** en la PC donde se descargó:

1. El **juego** en Unity (desarrollo) y su compilación para Windows.
2. La **base de datos** PostgreSQL.
3. La **API** de datos.
4. El **servidor dedicado** del juego.
5. El acceso de **otros jugadores** por Tailscale y el ZIP que se les entrega.

Cada parte se puede usar por separado:

- **Solo quieres jugar:** sigue [Solo quiero jugar](#solo-quiero-jugar). No necesitas nada más de esta guía.
- **Solo quieres abrir el juego en Unity:** basta con las secciones 1, 2 y 3.

---

## Solo quiero jugar

No hace falta instalar Unity, PostgreSQL, la API ni el servidor, ni clonar el repositorio. Solo necesitas Windows de 64 bits y el archivo **`RaceBall-Entre-Redes.zip`** (unos 162 MB). Pídeselo a quien administra el servidor o, si tienes acceso al repositorio, descárgalo de `server-host/RaceBall-Entre-Redes.zip` con el botón **Download raw file** de GitHub.

Descomprime el ZIP **completo** antes de abrir el juego; no lo ejecutes desde dentro del ZIP. Si aparece "Windows protegió su PC", pulsa **Más información → Ejecutar de todas formas**.

### Un solo jugador (sin servidor ni Tailscale)

1. Abre **`RaceBall.exe`**.
2. Escribe tu nombre y elige **Single Player**.
3. Elige una pista.

El perfil, los récords y las bolas desbloqueadas se guardan solo en tu PC.

### Multijugador

1. Instala [Tailscale](https://tailscale.com/download) y entra a la red del servidor con la invitación que te envíen. Debe aparecer conectado.
2. Abre **`Jugar.bat`**. Así tu perfil y tus tiempos se guardan en la base de datos del servidor.
3. Elige el modo:
   - **Online Multiplayer:** un jugador crea la sala y comparte el código de 6 caracteres. Juegan 2 o 3.
   - **Global Ranking:** el torneo de cuatro pistas empieza solo al reunirse 3 jugadores.

La PC servidor debe estar encendida, con la base de datos, la API y el servidor del juego funcionando (sección 8). Todos deben usar el ZIP más reciente: si aparece *Incompatible game version*, pide uno nuevo. Para otros errores, mira la sección 9.

---

## 0. Cómo encajan las piezas

```
PC del jugador                 Tailscale (red privada)          ESTA PC (servidor)
──────────────                 ───────────────────────          ──────────────────
RaceBall.exe / Jugar.bat ──►  <tu-pc>.ts.net:27777 (UDP) ─►  Servidor del juego   IP Tailscale:27777 (Netcode, DTLS)
                         ──►  <tu-pc>.ts.net:8443        ─►  API                  127.0.0.1:5080
                                                                    │
                                                                    ▼
                                                              PostgreSQL           127.0.0.1:55432
```

- El multijugador usa **Netcode for GameObjects** (Unity Transport sobre UDP, cifrado DTLS). El servidor del juego escucha en la IP de Tailscale de esta PC y el firewall solo admite direcciones de Tailscale; la API y PostgreSQL escuchan en `127.0.0.1`. Nada queda expuesto a internet: Tailscale es la única puerta de entrada.
- Orden de encendido: **PostgreSQL → API → servidor del juego**. Para apagar, al revés.

---

## 1. Requisitos

Instala esto en la PC nueva (Windows 10/11 de 64 bits):

| Programa | Versión | Para qué | Dónde |
|---|---|---|---|
| Git para Windows | Reciente | Descargar el repositorio. Incluye OpenSSL, que usan los scripts del servidor | https://git-scm.com/download/win (deja la ruta por defecto `C:\Program Files\Git`) |
| Git LFS | 3.x | Descargar la música y el ZIP (archivos grandes) | Viene con Git para Windows; si no, https://git-lfs.com |
| Unity Hub + **Unity 6000.6.8f1** | Exactamente esa versión | Abrir y compilar el juego | https://unity.com/download. Al instalar el Editor marca **Windows Build Support (Mono)** |
| .NET SDK | **10** | Ejecutar la API | https://dotnet.microsoft.com/download/dotnet/10.0 |
| PostgreSQL | **18** | La base de datos | https://www.postgresql.org/download/windows/ (instalador de EDB, ruta por defecto `C:\Program Files\PostgreSQL\18`) |
| Tailscale | Reciente | Que jueguen personas de otras redes | https://tailscale.com/download |

Notas:

- La base de datos del repositorio es de **PostgreSQL 18**: con otra versión no arranca.
- El instalador de PostgreSQL crea su propio servicio en el puerto `5432` y te pide una contraseña para él. Ese servicio **no** es el de Race Ball: Race Ball usa su propia carpeta de datos en el puerto `55432`. Puedes dejar el servicio como está.
- Comprueba que todo quedó instalado:

```powershell
git --version
git lfs version
dotnet --version
& 'C:\Program Files\PostgreSQL\18\bin\pg_ctl.exe' --version
& 'C:\Program Files\Git\mingw64\bin\openssl.exe' version
tailscale version
```

---

## 2. Descargar el repositorio

El repositorio es **privado**: tu cuenta de GitHub necesita acceso de colaborador a `FrankQuel/race-ball`. La primera vez Git abrirá una ventana para iniciar sesión en GitHub.

Elige una carpeta **fuera de OneDrive** (la base de datos cambia muchos archivos y la sincronización puede corromperla) y ejecuta:

```powershell
cd "$env:USERPROFILE\Documents"
git lfs install
git clone --branch feature/netcode-gameobjects https://github.com/FrankQuel/race-ball.git proyecto_U2
cd proyecto_U2
git lfs pull
```

> Mientras estos cambios no estén unidos a `main`, todo vive en la rama `feature/netcode-gameobjects` (base de datos + multijugador con Netcode for GameObjects). `feature/database-integration` y `main` tienen el multijugador anterior por TCP/TLS, que no es compatible con esta guía ni con el ZIP nuevo. Cuando se una, basta con `git clone https://github.com/FrankQuel/race-ball.git proyecto_U2`.

Comprueba que la música y el ZIP se descargaron de verdad (y no como "punteros" de pocos bytes):

```powershell
git lfs ls-files
Get-Item ".\race-ball\Assets\_RaceBall\Audio\Music\Menus\Main Music.wav" | Select-Object Length
```

Debe listar 9 archivos y `Main Music.wav` debe pesar unos 41 MB. Si pesa menos de 1 KB, repite `git lfs pull`.

Resultado:

```
proyecto_U2\
├── race-ball\        proyecto Unity del juego
├── race-ball-api\    API + base de datos (.local\)
├── server-host\      scripts del servidor dedicado
├── README.md
└── *.md              guías
```

**Todos los comandos de esta guía se ejecutan en PowerShell desde la carpeta `proyecto_U2`**, salvo que se indique otra.

---

## 3. El juego en Unity (desarrollo)

1. Abre **Unity Hub → Projects → Add → Add project from disk** y elige la carpeta **`proyecto_U2\race-ball`** (la que contiene `Assets`), no la raíz del repositorio.
2. Si Unity Hub avisa que falta la versión, instala **6000.6.8f1** con **Windows Build Support (Mono)**.
3. Abre el proyecto. **La primera apertura tarda bastante** (Unity crea la carpeta `Library`, unos 1,8 GB). Espera a que termine la barra de importación.
4. Abre **Assets → _RaceBall → Scenes → Menus → TitleScreen** y pulsa **Play**.

Modos del juego (menú **Race Ball → Environment**):

| Modo | Qué hace |
|---|---|
| **Development** | Todo dentro de esta PC: salas simuladas con bots (tecla **F8**). No usa servidor, API ni base de datos. Ideal para probar jugabilidad |
| **Production** | El juego real: se conecta al servidor dedicado. Necesita las secciones 4 a 7 |

Para jugar **Global Ranking desde el Editor** en modo Production crea `race-ball\Assets\StreamingAssets\RaceBallServer.json` (lo ignora Git a propósito) con la dirección del servidor y su certificado público; ver la sección 7.5.

### 3.1 Compilar el juego para Windows

El servidor dedicado y el ZIP de jugadores se generan a partir de **`race-ball\Build\Windows\RaceBall.exe`**. Los scripts esperan exactamente esa ruta y ese nombre.

Forma recomendada (con **Unity cerrado** y después de haber abierto el proyecto al menos una vez):

```powershell
$env:RACE_BALL_BUILD_DIR = "$PWD\race-ball\Build\Windows"
Start-Process 'C:\Program Files\Unity\Hub\Editor\6000.6.8f1\Editor\Unity.exe' -ArgumentList '-batchmode','-quit','-projectPath',"`"$PWD\race-ball`"",'-executeMethod','RaceBall.StageThree.Editor.PhaseThreeVerification.Build','-logFile',"`"$env:TEMP\RaceBall-build.log`"" -Wait
Select-String "$env:TEMP\RaceBall-build.log" -Pattern 'RACEBALL BUILD|Build Finished|error CS'
```

Debe aparecer `Build Finished, Result: Success` y `RACEBALL BUILD ... bytes`. Tarda varios minutos.

Si prefieres compilar desde el Editor (**File → Build Profiles → Windows → Build**), elige la carpeta `race-ball\Build\Windows` y comprueba que el ejecutable se llame **`RaceBall.exe`**; si sale con otro nombre (por ejemplo `Race Ball.exe`), renómbralo.

---

## 4. La base de datos (PostgreSQL)

La base de datos completa viene en el repositorio, en `race-ball-api\.local\pgdata` (puerto `55432`, bases `raceball_dev` y `raceball_test`). Las contraseñas están en `race-ball-api\.local\dev-secrets.json`.

### 4.1 Primera vez: recrear las carpetas vacías

**Git no guarda carpetas vacías** y PostgreSQL necesita 13 de ellas. Sin este paso la base no arranca. Ejecútalo una sola vez después de clonar:

```powershell
'pg_commit_ts','pg_dynshmem','pg_notify','pg_replslot','pg_serial','pg_snapshots','pg_stat_tmp','pg_tblspc','pg_twophase','pg_logical\mappings','pg_logical\snapshots','pg_wal\archive_status','pg_wal\summaries' | ForEach-Object { New-Item -ItemType Directory -Force (Join-Path '.\race-ball-api\.local\pgdata' $_) | Out-Null }
```

Si existe un archivo `race-ball-api\.local\pgdata\postmaster.pid` y PostgreSQL **no** está corriendo, bórralo (es un resto de un apagado incompleto).

### 4.2 Encender

```powershell
cd .\race-ball-api
& 'C:\Program Files\PostgreSQL\18\bin\pg_ctl.exe' -D .local\pgdata -o '-p 55432 -c listen_addresses=127.0.0.1' -l .local\postgres.log -w start
cd ..
```

Debe decir `servidor iniciado`. Si falla, el motivo está en `race-ball-api\.local\postgres.log`.

### 4.3 Verla en pgAdmin (opcional)

pgAdmin viene con PostgreSQL. **Servers → Register → Server…**:

| Campo | Valor |
|---|---|
| Host | `127.0.0.1` |
| Port | `55432` |
| Maintenance database | `raceball_dev` |
| Username | `raceball_dev` |
| Password | el valor de `devPassword` en `race-ball-api\.local\dev-secrets.json` |

Las tablas aparecen después de encender la API por primera vez (ella crea o actualiza el esquema). El ranking: `select * from leaderboard_entries;`.

### 4.4 Plan B: base de datos nueva y vacía

Si la base del repositorio no arranca (por ejemplo, otra versión de PostgreSQL), crea una nueva con las **mismas contraseñas**, para que la API funcione sin tocar su configuración:

```powershell
cd .\race-ball-api
$s = Get-Content .local\dev-secrets.json -Raw | ConvertFrom-Json
Rename-Item .local\pgdata pgdata-repositorio
Set-Content .local\superpw.txt $s.superPassword -NoNewline
& 'C:\Program Files\PostgreSQL\18\bin\initdb.exe' -D .local\pgdata -U raceball_admin --auth=scram-sha-256 --pwfile=.local\superpw.txt -E UTF8
Remove-Item .local\superpw.txt
& 'C:\Program Files\PostgreSQL\18\bin\pg_ctl.exe' -D .local\pgdata -o '-p 55432 -c listen_addresses=127.0.0.1' -l .local\postgres.log -w start
$env:PGPASSWORD = $s.superPassword
& 'C:\Program Files\PostgreSQL\18\bin\psql.exe' -h 127.0.0.1 -p 55432 -U raceball_admin -d postgres -c "CREATE ROLE raceball_dev LOGIN PASSWORD '$($s.devPassword)';" -c "CREATE DATABASE raceball_dev OWNER raceball_dev;" -c "CREATE ROLE raceball_test LOGIN PASSWORD '$($s.testPassword)';" -c "CREATE DATABASE raceball_test OWNER raceball_test;"
Remove-Item Env:PGPASSWORD
cd ..
```

La API crea las tablas sola al arrancar. El ranking empieza vacío. Para recuperar datos de un respaldo de `.local\backups\` usa `pg_restore` (`pg_restore -h 127.0.0.1 -p 55432 -U raceball_dev -d raceball_dev --clean <archivo.dump>`).

---

## 5. La API

La configuración ya viene lista en `race-ball-api\src\RaceBall.Api\appsettings.Local.json` (cadena de conexión y token del servidor).

Ábrela en **una ventana de PowerShell propia que se queda abierta** mientras se juega:

```powershell
cd .\race-ball-api
dotnet run --project src\RaceBall.Api --no-launch-profile --urls http://127.0.0.1:5080
```

- La primera vez descarga paquetes y compila (puede tardar un minuto).
- Espera `Now listening on: http://127.0.0.1:5080` y `Hosting environment: Production`.
- Comprueba desde otra ventana o el navegador: `http://127.0.0.1:5080/health` → `{"status":"ok","schema":"001_schema"}`.
- Se apaga con **Ctrl+C** en su ventana.

Pruebas automáticas (opcional; usan y **vacían** la base `raceball_test`, con PostgreSQL encendido):

```powershell
cd .\race-ball-api
dotnet test
cd ..
```

Deben pasar las 12.

---

## 6. El servidor dedicado del juego

Necesita la compilación de la sección 3.1.

### 6.1 Instalar (una vez, y cada vez que recompiles el juego)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\server-host\Install-RaceBallServer.ps1
```

Qué hace:

- Copia el juego compilado a `%LOCALAPPDATA%\RaceBallServer\app`.
- Crea `%LOCALAPPDATA%\RaceBallServer\data` (el registro local del servidor) si no existe; nunca lo borra.
- **Genera un certificado nuevo** para esta PC en `%LOCALAPPDATA%\RaceBallServer\cert` y muestra su huella (`Certificate SHA-256: ...`). Con él se cifra (DTLS) la conexión de Netcode; el ZIP de jugadores lleva su parte pública.
- Guarda cifrados con DPAPI la contraseña del certificado y el token de la API (tomado de `race-ball-api\.local\dev-secrets.json`).
- Copia el lanzador `Start-RaceBall.ps1`.

> **Por qué un certificado nuevo:** el certificado guardado en `server-host\secrets\cert\` está protegido con DPAPI, que solo funciona en la PC y la cuenta de Windows donde se creó. En otra PC no se puede usar, así que el instalador crea uno propio. Por eso hay que generar un ZIP nuevo para los jugadores (sección 7.3).

Si el servidor ya estaba corriendo desde esa carpeta, deténlo antes de reinstalar (sección 8).

### 6.2 Encender

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\RaceBallServer\Start-RaceBall.ps1" -Storage remote -Bind tailscale
```

Debe responder `RACE BALL AUTHORITY LISTENING on 100.x.y.z:27777 (UDP + DTLS, Netcode for GameObjects, ...)`. Corre en segundo plano, sin ventana; su registro está en `%LOCALAPPDATA%\RaceBallServer\server.log`.

- `-Bind tailscale`: escucha en la IP de Tailscale para que entren los jugadores de tu red Tailscale (necesita Tailscale conectado y la regla de firewall de la sección 7.1). Sin esta opción escucha en `127.0.0.1` y solo se puede jugar desde esta PC.

- `-Storage remote`: guarda los resultados en la base de datos a través de la API (si la API está apagada, los guarda en cola y los envía cuando vuelve).
- `-Storage local`: sin base de datos; solo el archivo `data\raceball-authority.json`.

El lanzador no duplica el servidor ni toca un puerto de otro programa.

---

## 7. Jugar desde otras redes (Tailscale) y el ZIP para jugadores

### 7.1 Tailscale en esta PC

1. Instala Tailscale e inicia sesión con tu cuenta.
2. En el panel https://login.tailscale.com/admin/dns activa **MagicDNS** y **HTTPS Certificates** (necesario para el puerto 8443).
3. Averigua el nombre de esta PC en Tailscale:

```powershell
(tailscale status --json | ConvertFrom-Json).Self.DNSName.TrimEnd('.')
```

Será algo como `mi-pc.tail1234.ts.net`. En el resto de la guía lo llamamos `<TU-PC>`.

4. Publica la API dentro de tu red Tailscale (queda guardado aunque reinicies):

```powershell
tailscale serve status
tailscale serve --bg --https=8443 http://127.0.0.1:5080
tailscale serve status
```

Debe aparecer `https://<TU-PC>:8443` **(tailnet only)**. Para quitarlo: `tailscale serve --https=8443 off`. El juego **no** usa `tailscale serve` (solo reenvía TCP y Netcode usa UDP): los jugadores se conectan directo a la IP de Tailscale de esta PC.

5. Permite el juego en el firewall de Windows, **una sola vez**, desde una PowerShell abierta **como administrador** en la carpeta `proyecto_U2`:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\server-host\Enable-RaceBallFirewall.ps1
```

Crea la regla `Race Ball server (Tailscale UDP)`: UDP 27777, solo desde direcciones de Tailscale (`100.64.0.0/10`) y solo para el servidor instalado.

6. Invita a los jugadores a tu red Tailscale (panel → **Users → Invite**) o comparte este equipo (**Machines → … → Share**).

### 7.2 Comprobar la API por Tailscale

Con PostgreSQL y la API encendidos, abre `https://<TU-PC>:8443/health` en el navegador. Debe responder `{"status":"ok",...}`.

### 7.3 Generar el ZIP para jugadores

El ZIP que viene en el repositorio apunta a la PC anterior y a su certificado. Genera uno nuevo para esta PC:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\server-host\New-ClientZip.ps1 -Endpoint "<TU-PC>:27777" -ApiUrl "https://<TU-PC>:8443/"
```

Crea `server-host\RaceBall-Entre-Redes.zip` (unos 162 MB) con:

- El juego compilado.
- `RaceBall_Data\StreamingAssets\RaceBallServer.json`: dirección del servidor, certificado público (PEM, sin clave privada) y huella del certificado de esta PC.
- `Jugar.bat`: abre el juego con el perfil sincronizado en la base de datos.
- `LEEME.txt`: instrucciones para el jugador.

Este ZIP reemplaza al del repositorio. Si no quieres subirlo a GitHub, no hagas commit de ese archivo.

### 7.4 Lo que hace cada jugador

1. Instala Tailscale y entra a tu red (con tu invitación).
2. Descomprime el ZIP **completo** en cualquier carpeta.
3. Abre **`Jugar.bat`** (Windows puede mostrar "Windows protegió su PC": **Más información → Ejecutar de todas formas**).
4. **Global Ranking**: el torneo empieza solo al reunir 3 jugadores. **Online Multiplayer**: uno crea la sala y comparte el código de 6 caracteres.

### 7.5 Jugar desde el Editor de Unity (opcional)

Copia a `race-ball\Assets\StreamingAssets\` el `RaceBallServer.json` que está dentro del ZIP generado en 7.3 (`RaceBall\RaceBall_Data\StreamingAssets\RaceBallServer.json`). Ya trae la dirección y el certificado público. En la PC servidor, si lo iniciaste sin `-Bind tailscale`, cambia su `endpoint` por `"127.0.0.1:27777"`.

Elige **Race Ball → Environment → Production** y pulsa Play.

> En una misma PC, el Editor y el juego compilado comparten la identidad del jugador si apuntan a la misma dirección. Netcode acepta la conexión más reciente y desconecta la anterior ("This player connected again from another game"). Usa direcciones distintas (una por Tailscale y otra por `127.0.0.1`) o PCs distintas.

---

## 8. Uso diario

### Encender todo (en este orden)

```powershell
# 1. Base de datos (desde proyecto_U2)
cd .\race-ball-api
& 'C:\Program Files\PostgreSQL\18\bin\pg_ctl.exe' -D .local\pgdata -o '-p 55432 -c listen_addresses=127.0.0.1' -l .local\postgres.log -w start
```

```powershell
# 2. API (en una ventana propia, desde proyecto_U2\race-ball-api)
dotnet run --project src\RaceBall.Api --no-launch-profile --urls http://127.0.0.1:5080
```

```powershell
# 3. Servidor del juego (en otra ventana)
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\RaceBallServer\Start-RaceBall.ps1" -Storage remote -Bind tailscale
```

Tailscale arranca solo con Windows y conserva el reenvío de la API.

### Ver el estado

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\server-host\Get-ServerStatus.ps1
```

Debe mostrar `ON` en PostgreSQL, API y Game server, la API respondiendo `ok`, la cola hacia la API sin pendientes ni rechazados, el reenvío 8443, la IP de Tailscale y la regla de firewall.

### Apagar todo (orden inverso)

1. Servidor del juego: `Stop-Process -Id <PID>` (el PID lo muestra `Get-ServerStatus.ps1`).
2. API: **Ctrl+C** en su ventana.
3. Base de datos (desde `race-ball-api`):

```powershell
& 'C:\Program Files\PostgreSQL\18\bin\pg_ctl.exe' -D .local\pgdata stop -m fast
```

Antes de cerrar las ventanas de PowerShell, sal de la carpeta `race-ball-api` (`cd ..`): Windows no deja mover ni borrar una carpeta en la que hay una terminal abierta.

### Después de cambiar el juego

1. Recompila (sección 3.1).
2. Detén el servidor del juego y ejecuta `Install-RaceBallServer.ps1` (sección 6.1). Conserva datos y certificado.
3. Enciéndelo de nuevo y genera un ZIP nuevo (sección 7.3). Servidor y jugadores deben usar siempre la misma versión.

---

## 9. Solución de problemas

| Síntoma | Causa probable | Solución |
|---|---|---|
| La música no suena o Unity dice que faltan WAV | Git LFS no descargó los archivos | `git lfs install` y `git lfs pull` |
| `pg_ctl` falla y el log dice `could not open directory "pg_notify"` (u otra carpeta) | Faltan las carpetas vacías | Paso 4.1 |
| `pg_ctl` dice que otro servidor podría estar corriendo | Quedó `postmaster.pid` | Si no hay PostgreSQL en el puerto 55432, borra `race-ball-api\.local\pgdata\postmaster.pid` |
| `pg_ctl` dice que la versión no es compatible | PostgreSQL distinto de 18 | Instala PostgreSQL 18 o usa el plan B (4.4) |
| La API muestra `password authentication failed` | La base no tiene las contraseñas de `appsettings.Local.json` | Usa la base del repositorio o el plan B (4.4), que usa las mismas contraseñas |
| La API muestra errores de conexión | PostgreSQL apagado | Enciéndelo primero (4.2) |
| `Install-RaceBallServer.ps1` dice `RaceBall.exe not found` | No compilaste el juego o quedó con otro nombre | Sección 3.1 |
| `Install-RaceBallServer.ps1` falla con `openssl` | Git no está en `C:\Program Files\Git` | Reinstala Git en la ruta por defecto |
| El lanzador dice `UDP port 27777 is used by another program` | Otro programa usa ese puerto | Ciérralo o usa `-Port` con otro número (y genera el ZIP con ese puerto) |
| El lanzador dice `Tailscale is not connected` | `-Bind tailscale` sin Tailscale conectado | Conecta Tailscale (`tailscale status`) |
| En el juego: *Race server unavailable* | Falta `RaceBallServer.json` o el servidor está apagado | Revisa el ZIP o la sección 7.5, y `Get-ServerStatus.ps1` |
| En el juego: *The race server could not be reached* | Servidor apagado, sin `-Bind tailscale`, falta la regla de firewall (7.1.5) o el ZIP trae el certificado de otra PC (el cifrado DTLS falla) | `Get-ServerStatus.ps1`; genera un ZIP nuevo (7.3) |
| En el juego: *Incompatible game version* | El ZIP del jugador y el servidor son de compilaciones distintas | Reinstala el servidor y reparte un ZIP nuevo con la misma compilación |
| `https://<TU-PC>:8443` no abre | HTTPS no activado en Tailscale o API apagada | Paso 7.1.2 y sección 5 |
| Un jugador no conecta | No está en tu red Tailscale | Que aparezca `<TU-PC>` en su lista de equipos de Tailscale |
| *This player connected again from another game* | Dos juegos en la misma PC con la misma identidad | Ver nota de la sección 7.5 |
| *This server already has an active room* | El servidor atiende una sola sala a la vez | Esperar a que termine la sala actual |

---

## 10. Seguridad

Este repositorio privado incluye, por decisión del propietario, contraseñas, el token de la API, la base de datos y una copia del certificado (ver la sección "Secretos versionados" del `README.md`). No lo hagas público. Si se filtra:

1. Genera contraseñas nuevas para `raceball_dev` y `raceball_test` (`ALTER ROLE ... PASSWORD ...`) y actualiza `dev-secrets.json`, `appsettings.Local.json` y `testsettings.Local.json`.
2. Genera un token nuevo de 64 caracteres hexadecimales, guarda su SHA-256 en `appsettings.Local.json` (`TokenSha256`) y el token en `dev-secrets.json` (`devAuthorityToken`); luego ejecuta `Install-RaceBallServer.ps1`.
3. Para un certificado nuevo, borra `%LOCALAPPDATA%\RaceBallServer\cert`, ejecuta `Install-RaceBallServer.ps1` y reparte un ZIP nuevo.
