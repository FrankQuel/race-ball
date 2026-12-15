# Builds the ZIP for players: the full Player, RaceBallServer.json (dedicated server endpoint + the public DTLS
# certificate of the server and its SHA-256 pin) and Jugar.bat, which starts the game with the profile mirrored to the
# Race Ball API. The game server speaks Netcode for GameObjects over UDP: players reach it directly through Tailscale
# (Start-RaceBall.ps1 -Bind tailscale), not through tailscale serve.
param(
    [string]$Build = (Join-Path $PSScriptRoot '..\race-ball\Build\Windows'),
    [string]$Endpoint = 'maseraid.tail53c0b6.ts.net:27777',
    [string]$ApiUrl = 'https://maseraid.tail53c0b6.ts.net:8443/',
    [string]$Output = (Join-Path $PSScriptRoot 'RaceBall-Entre-Redes.zip')
)
$ErrorActionPreference = 'Stop'
$certDir = Join-Path $env:LOCALAPPDATA 'RaceBallServer\cert'
$fingerprint = (Get-Content (Join-Path $certDir 'certificate-sha256.txt')).Trim()
if ($fingerprint -notmatch '^[0-9A-Fa-f]{64}$') { throw 'Certificate fingerprint not found. Run Install-RaceBallServer.ps1 first.' }
# Public certificate only (never the PFX): the client validates the DTLS handshake against it.
$certificate = [IO.File]::ReadAllText((Join-Path $certDir 'raceball-cert.pem')).Replace("`r`n", "`n")
if ($certificate -notmatch '-----BEGIN CERTIFICATE-----') { throw 'raceball-cert.pem not found. Run Install-RaceBallServer.ps1 first.' }
if ($ApiUrl -notmatch '^https://') { throw 'Players need an https API address.' }

$stageRoot = Join-Path $env:TEMP "RaceBall-client-$(Get-Random)"
$stage = Join-Path $stageRoot 'RaceBall'
New-Item -ItemType Directory -Force $stage | Out-Null
try {
    Get-ChildItem (Resolve-Path $Build) | Where-Object Name -notlike '*BackUpThisFolder*' | Copy-Item -Destination $stage -Recurse
    $streaming = Join-Path $stage 'RaceBall_Data\StreamingAssets'
    New-Item -ItemType Directory -Force $streaming | Out-Null
    $utf8 = New-Object Text.UTF8Encoding $false
    $deployment = [ordered]@{ endpoint = $Endpoint; certificateSha256 = $fingerprint; certificate = $certificate }
    [IO.File]::WriteAllText((Join-Path $streaming 'RaceBallServer.json'), ($deployment | ConvertTo-Json -Compress), $utf8)

    $bat = "@echo off`r`nrem Race Ball con perfil sincronizado en la base de datos del servidor.`r`n" +
        "set RACE_BALL_STORAGE=remote`r`nset RACE_BALL_API_URL=$ApiUrl`r`nstart `"`" `"%~dp0RaceBall.exe`"`r`n"
    [IO.File]::WriteAllText((Join-Path $stage 'Jugar.bat'), $bat, (New-Object Text.ASCIIEncoding))

    $readme = @"
RACE BALL - multijugador entre redes

1. Instala Tailscale y entra a la red del anfitrion (equipo maseraid). Debe aparecer conectado.
2. Descomprime esta carpeta completa (no ejecutes el juego dentro del ZIP).
3. Abre Jugar.bat. Asi tu perfil, tiempos y skins se guardan en la base de datos del servidor.
   (RaceBall.exe directo tambien juega en linea, pero guarda el perfil solo en esta PC.)
4. Global Ranking: el torneo empieza solo al reunirse 3 jugadores.
   Online Multiplayer: crea una sala privada y comparte el codigo.

Servidor de juego: $Endpoint (UDP, Netcode for GameObjects, cifrado DTLS)
API de datos:      $ApiUrl
Tu identidad de perfil queda en %USERPROFILE%\AppData\LocalLow\DefaultCompany\Race Ball\raceball-profile-v1.json.remote.key
(no la compartas; copiala a otra PC solo si quieres usar el mismo perfil alli).
"@
    [IO.File]::WriteAllText((Join-Path $stage 'LEEME.txt'), $readme, $utf8)

    if (Test-Path $Output) { Remove-Item $Output -Force }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $Output, [IO.Compression.CompressionLevel]::Optimal, $true)
}
finally { Remove-Item $stageRoot -Recurse -Force -ErrorAction SilentlyContinue }
"{0:N0} MB  {1}" -f ((Get-Item $Output).Length / 1MB), $Output
