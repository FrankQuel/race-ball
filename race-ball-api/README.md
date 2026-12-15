# RACE BALL data API

API HTTPS en C# (ASP.NET Core 10 + Npgsql + Dapper) sobre PostgreSQL para la persistencia remota de RACE BALL, según `DATABASE_INTEGRATION_GUIDE.md`. El juego Unity vive en `../race-ball` y nunca recibe la cadena de conexión: habla con esta API.

```
Cliente Unity ──Netcode (UDP + DTLS)──► Autoridad dedicada ──HTTPS (token de servicio)──► API ──► PostgreSQL
      └──────────────────HTTPS (token de dispositivo)─────────────────────────────────┘
```

## Estructura

| Ruta | Contenido |
|---|---|
| `src/RaceBall.Api/Program.cs` | Configuración, autenticación, límites de peticiones, migraciones y registro de autoridades |
| `src/RaceBall.Api/Migrations/001_schema.sql` | Esquema de la guía (sección 4) con catálogo de 9 skins y 4 pistas |
| `src/RaceBall.Api/Endpoints/` | Rutas de jugador (`/v1/me/...`, `/v1/profiles`) y de autoridad (`/v1/authority/...`, `/v1/leaderboard`) |
| `src/RaceBall.Api/Domain/` | Contratos JSON, copia de `RaceStandings` y validación de resultados oficiales |
| `tests/RaceBall.Api.Tests/` | Pruebas de integración contra una base real (`raceball_test`) |

## Identidades

- **Autoridad (servidor dedicado):** token opaco de 64 hexadecimales en `RACE_BALL_API_TOKEN` del dedicado. La API solo guarda su SHA-256 (`RaceBall:Authorities`). Es la única identidad que puede publicar resultados oficiales.
- **Jugador:** el juego genera un token de dispositivo (`raceball-profile-v1.json.remote.key`). La API guarda su SHA-256 como `subject` del emisor `raceball-device`. El GUID local se registra como alias, nunca como prueba de identidad.
- Las cuentas de la autoridad se vinculan como `authority:<id>` / `<id de cuenta>`. El vínculo entre la cuenta del dedicado y el perfil del dispositivo queda pendiente (requiere un mensaje nuevo en el protocolo).

## Rutas

| Ruta | Permiso | Notas |
|---|---|---|
| `GET /health` | — | Estado y versión del esquema |
| `GET /v1/skins` | — | Catálogo |
| `POST /v1/profiles` | — (límite por IP) | Idempotente por token. 409 si el alias local pertenece a otro jugador |
| `GET/PATCH /v1/me/profile` | Jugador | `PATCH` exige `If-Match` (428 sin él, 412 si cambió en otro equipo) |
| `POST /v1/me/legacy-link` | Jugador | Registra el GUID local como alias |
| `PUT /v1/me/equipped-skin` | Jugador | 403 si la skin está bloqueada, 412 por versión |
| `GET/PATCH /v1/me/settings` | Jugador | Solo preferencias portables: `bloom`, `motionBlur`, `language`, `cameraSensitivity` |
| `GET /v1/me/progress`, `/v1/me/stats`, `/v1/me/history` | Jugador | Historial paginado por cursor |
| `POST /v1/me/individual-results` | Jugador | Idempotente por jugador/carrera. Sin efecto competitivo; desbloquea skins 1–4 |
| `POST /v1/authority/players` | Autoridad | Registra o renombra una cuenta del dedicado |
| `POST /v1/authority/race-results` | Autoridad | Sala privada (`online/<id>`): cuenta llegada online y skin 5 |
| `POST /v1/authority/tournament-results` | Autoridad | Torneo (`rank/<id>`): 4 rondas, puntos 100/60/30, estadísticas y skins 6–8 |
| `GET /v1/leaderboard` | — o autoridad | Orden de `AuthorityStore.Board`, cursor y búsqueda `?search=` |
| `GET /v1/leaderboard/position/{playerId}` | — | Posición individual |

Los resultados oficiales se validan (3 pilotos y pista 3 en torneo, sin bots, tiempos positivos o -1, puestos y puntos recalculados) y se escriben en **una transacción** con recibo en `result_receipts`: el mismo contenido devuelve el mismo recibo, un contenido distinto con la misma clave devuelve 409 y queda auditado en `result_conflicts`.

## Desarrollo local

Requisitos: .NET SDK 10 o superior y PostgreSQL 16+.

1. Crea una base y un rol propios del entorno (no compartas la base entre DEVELOPMENT y PRODUCTION).
2. Copia `src/RaceBall.Api/appsettings.Local.example.json` a `appsettings.Local.json` y rellena la cadena de conexión, el `Id` de la autoridad y el SHA-256 en hexadecimal minúsculo del token del dedicado.
3. Ejecuta:

```powershell
dotnet run --project src/RaceBall.Api --urls http://127.0.0.1:5080
Invoke-RestMethod http://127.0.0.1:5080/health
```

La API aplica las migraciones al iniciar (`RaceBall:ApplyMigrations=false` lo desactiva). En este equipo se creó una instancia aislada en `.local/pgdata` (puerto `55432`, versionada en el repositorio privado por decisión del propietario) con las bases `raceball_dev` y `raceball_test`. Para arrancarla tras reiniciar Windows:

```powershell
& 'C:\Program Files\PostgreSQL\18\bin\pg_ctl.exe' -D .local\pgdata -o "-p 55432 -c listen_addresses=127.0.0.1" -l .local\postgres.log start
```

Pruebas (usan `tests/RaceBall.Api.Tests/testsettings.Local.json` y vacían `raceball_test`):

```powershell
dotnet test
```

## Conectar el juego

En el dedicado (PowerShell del servidor), además de su configuración habitual:

```powershell
$env:RACE_BALL_STORAGE = 'remote'
$env:RACE_BALL_API_URL = 'https://api.ejemplo.com'      # http solo se acepta para localhost
$env:RACE_BALL_API_TOKEN = Read-Host 'Token de la autoridad' -MaskInput
```

En un cliente basta con `RACE_BALL_STORAGE=remote` y `RACE_BALL_API_URL`. Sin esas variables el juego sigue en `local` exactamente como antes.

## Producción

Pendiente de decisión del operador: alojamiento (Supabase, Neon o PostgreSQL propio), HTTPS delante de la API, copias de seguridad y rotación de tokens. Usa una base distinta para PRODUCTION, un rol de aplicación con mínimo privilegio y aplica las migraciones con un rol propietario separado.
