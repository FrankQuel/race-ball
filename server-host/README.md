# Servidor de RACE BALL en esta PC (juego + API + base de datos)

| Componente | Dirección | Expuesto por Tailscale (solo tailnet) |
|---|---|---|
| PostgreSQL 18 (clúster propio) | `127.0.0.1:55432`, datos en `race-ball-api\.local\pgdata` | No |
| API Race Ball (.NET) | `http://127.0.0.1:5080` | `https://maseraid.tail53c0b6.ts.net:8443` |
| Servidor dedicado del juego | `127.0.0.1:27777`, PRODUCTION, almacenamiento `remote` | `maseraid.tail53c0b6.ts.net:27778` |

| Elemento | Valor |
|---|---|
| Carpeta del servidor | `%LOCALAPPDATA%\RaceBallServer\` (`app\`, `data\`, `cert\`, `server.log`, `backups\`) |
| Lanzador | `%LOCALAPPDATA%\RaceBallServer\Start-RaceBall.ps1 -Storage remote` |
| Huella SHA-256 | `FBD163551C603E89953C5AA86982623B100E7E849402E9ABBD0C57A57E199EFB` (`cert\certificate-sha256.txt`) |
| Cliente para jugadores | `RaceBall-Entre-Redes.zip` (`Jugar.bat` + `RaceBallServer.json` + `LEEME.txt`) |
| Revisión | rama `feature/database-integration` (sobre `main` `d6d3ab6`), protocolo 7 |

Secretos: la contraseña del PFX (`cert\pfx-password.dpapi`) y el token de autoridad de la API (`cert\api-token.dpapi`) están cifrados con DPAPI; solo esta cuenta de Windows en esta PC puede leerlos. Las contraseñas de PostgreSQL están en `race-ball-api\.local\dev-secrets.json` y `appsettings.Local.json`. Por decisión del propietario, estos archivos y una copia de `cert\` (en `server-host/secrets/cert/`) están versionados en el repositorio privado; nada de esto va al ZIP de jugadores.

## Encender todo (en este orden)

Abre una ventana de PowerShell en `proyecto_U2\race-ball-api`.

**1. Base de datos**

```powershell
& 'C:\Program Files\PostgreSQL\18\bin\pg_ctl.exe' -D .local\pgdata -o '-p 55432 -c listen_addresses=127.0.0.1' -l .local\postgres.log -w start
```

Debe decir `servidor iniciado`. La ventana queda libre.

**2. API** (en una ventana que se queda abierta mientras se juega)

```powershell
dotnet run --project src\RaceBall.Api --no-launch-profile --urls http://127.0.0.1:5080
```

Espera `Now listening on: http://127.0.0.1:5080` y `Hosting environment: Production`. Comprobación desde otra ventana: `http://127.0.0.1:5080/health` → `{"status":"ok",...}`.

**3. Servidor del juego**

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\RaceBallServer\Start-RaceBall.ps1" -Storage remote
```

Debe decir `RACE BALL AUTHORITY LISTENING on 127.0.0.1:27777 (PID ..., storage remote)`.

**4. Tailscale**: arranca solo con Windows y los reenvíos `27778` y `8443` se conservan. Comprobación:

```powershell
tailscale serve status
```

**5. Estado general**

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Get-ServerStatus.ps1
```

(desde la carpeta `server-host`).

## Apagar todo (orden inverso)

1. Servidor del juego: `Get-ServerStatus.ps1` muestra su PID; `Stop-Process -Id <PID>`. Los resultados que no alcanzaron la API quedan en `data\raceball-authority-outbox.json` y se envían al volver a encenderlo.
2. API: `Ctrl+C` en su ventana.
3. Base de datos: `& 'C:\Program Files\PostgreSQL\18\bin\pg_ctl.exe' -D .local\pgdata stop -m fast` (desde `race-ball-api`).

## Jugadores

1. Instalar Tailscale y entrar a la tailnet (invitación o equipo compartido `maseraid`).
2. Descomprimir `RaceBall-Entre-Redes.zip` y abrir `Jugar.bat`.
3. Global Ranking empieza al reunir 3 jugadores; Online Multiplayer permite salas privadas por código.

## Scripts

| Script | Uso |
|---|---|
| `Install-RaceBallServer.ps1` | Copia el Player, genera el certificado (si no existe), guarda el token de la API con DPAPI y copia el lanzador. No toca `data\` |
| `Start-RaceBall.ps1` | Lanzador (`-Storage local` o `remote`); se copia a `%LOCALAPPDATA%\RaceBallServer\` |
| `New-ClientZip.ps1` | Genera el ZIP de jugadores con `Jugar.bat`, endpoint y huella |
| `Probe-RaceBall.ps1` | Sonda del protocolo: TLS con huella, `hello`, tabla o cola de Global Ranking |
| `Test-Isolated.ps1` | Instancia temporal en el puerto 27787 con datos aislados y prueba de tres jugadores |
| `Get-ServerStatus.ps1` | Estado de puertos, procesos, datos, log y Tailscale |
| `Inspect-Host.ps1` | Inspección previa de la PC |

Tras recompilar el juego: `Install-RaceBallServer.ps1` (con el servidor detenido) y `New-ClientZip.ps1`, y reparte el ZIP nuevo.

## Migrar el ranking de la laptop anterior

1. Coordina el cierre de partidas y detén el dedicado de la laptop.
2. Detén este servidor.
3. Copia `raceball-authority.json` y su `.bak` de la laptop a `%LOCALAPPDATA%\RaceBallServer\data\` (conserva los originales allí).
4. Inicia con `-Storage remote`: el historial se importa una sola vez a la base de datos. Los jugadores conservan su identidad solo si migran su credencial local, porque cambian la dirección y la huella.
