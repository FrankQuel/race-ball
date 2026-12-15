# RACE BALL

Repositorio con las tres partes del sistema, cada una en su carpeta:

| Carpeta | Qué es | Cómo se usa |
|---|---|---|
| [`race-ball/`](race-ball/README.md) | Proyecto Unity del juego (desarrollo) | Se abre con Unity Hub (Unity 6000.6.8f1) y se compila a `race-ball/Build/Windows` |
| [`race-ball-api/`](race-ball-api/README.md) | API de datos: ASP.NET Core 10 + Npgsql + Dapper sobre PostgreSQL | `dotnet run --project src\RaceBall.Api --no-launch-profile --urls http://127.0.0.1:5080` |
| [`server-host/`](server-host/README.md) | Scripts para alojar el servidor dedicado, publicarlo por Tailscale y generar el ZIP de jugadores | `Install-RaceBallServer.ps1`, `Start-RaceBall.ps1 -Storage remote`, `New-ClientZip.ps1` |

Guías del proyecto: [`INSTALLATION_GUIDE.md`](INSTALLATION_GUIDE.md), [`DATABASE_INTEGRATION_GUIDE.md`](DATABASE_INTEGRATION_GUIDE.md) y [`SERVER_HOST_MIGRATION_GUIDE.md`](SERVER_HOST_MIGRATION_GUIDE.md).

## Clonar

```powershell
git lfs install
git clone https://github.com/FrankQuel/race-ball.git
cd race-ball
git lfs pull
```

En Unity Hub agrega la subcarpeta `race-ball/` (la que contiene `Assets/`), no la raíz del repositorio.

## Qué no se versiona

- Secretos: `race-ball-api/.local/` (clúster PostgreSQL local y contraseñas), `appsettings.Local.json`, `testsettings.Local.json`, certificados y PFX.
- Archivos generados: `race-ball/Library/`, `race-ball/Build/`, `bin/`, `obj/` y los ZIP o copias para jugadores (`RaceBall-Entre-Redes`).
