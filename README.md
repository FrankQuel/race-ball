# RACE BALL

Repositorio con las tres partes del sistema, cada una en su carpeta:

| Carpeta | Qué es | Cómo se usa |
|---|---|---|
| [`race-ball/`](race-ball/README.md) | Proyecto Unity del juego (desarrollo). Multijugador con **Netcode for GameObjects** (UDP + DTLS) | Se abre con Unity Hub (Unity 6000.6.8f1) y se compila a `race-ball/Build/Windows` |
| [`race-ball-api/`](race-ball-api/README.md) | API de datos: ASP.NET Core 10 + Npgsql + Dapper sobre PostgreSQL | `dotnet run --project src\RaceBall.Api --no-launch-profile --urls http://127.0.0.1:5080` |
| [`server-host/`](server-host/README.md) | Scripts para alojar el servidor dedicado, publicarlo por Tailscale y generar el ZIP de jugadores | `Install-RaceBallServer.ps1`, `Start-RaceBall.ps1 -Storage remote -Bind tailscale`, `New-ClientZip.ps1`, `Test-Netcode.ps1` |

**Para descargar el repositorio y dejar todo funcionando en una PC nueva, sigue [`PUESTA_EN_MARCHA.md`](PUESTA_EN_MARCHA.md).**

Guías del proyecto: [`INSTALLATION_GUIDE.md`](INSTALLATION_GUIDE.md), [`DATABASE_INTEGRATION_GUIDE.md`](DATABASE_INTEGRATION_GUIDE.md) y [`SERVER_HOST_MIGRATION_GUIDE.md`](SERVER_HOST_MIGRATION_GUIDE.md).

## Clonar

```powershell
git lfs install
git clone https://github.com/FrankQuel/race-ball.git
cd race-ball
git lfs pull
```

En Unity Hub agrega la subcarpeta `race-ball/` (la que contiene `Assets/`), no la raíz del repositorio.

## Secretos versionados (repositorio privado)

Por decisión del propietario, este repositorio incluye material sensible. No lo hagas público ni lo compartas fuera del equipo:

- `race-ball-api/.local/`: clúster PostgreSQL 18 de desarrollo (`pgdata/`, puerto 55432), contraseñas y token de autoridad (`dev-secrets.json`), respaldos `pg_dump` (`backups/`) y su registro.
- `race-ball-api/src/RaceBall.Api/appsettings.Local.json` y `race-ball-api/tests/RaceBall.Api.Tests/testsettings.Local.json`: cadenas de conexión con contraseña.
- `server-host/secrets/cert/`: copia del certificado del servidor (`raceball.pfx` con clave privada, `.der`, `.pem`, huella). Los `.dpapi` solo los descifra la cuenta de Windows que los creó.
- `server-host/RaceBall-Entre-Redes.zip`: el ZIP de jugadores, guardado con Git LFS.

Si alguno se filtra, cámbialo: genera contraseñas y token nuevos, y un certificado nuevo con `Install-RaceBallServer.ps1` tras borrar `%LOCALAPPDATA%\RaceBallServer\cert` (luego reparte un ZIP con la nueva huella).

## Qué no se versiona

Archivos generados: `race-ball/Library/`, `race-ball/Build/`, `bin/`, `obj/` y la copia descomprimida para jugadores (`RaceBall-Entre-Redes/` y su ZIP duplicado en la raíz).
