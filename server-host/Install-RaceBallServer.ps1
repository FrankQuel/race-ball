# Installs the Race Ball dedicated server on this PC (SERVER_HOST_MIGRATION_GUIDE.md, sections 1-2).
# Creates %LOCALAPPDATA%\RaceBallServer with app\, data\, cert\, the launcher and a DPAPI-protected PFX password.
# Safe to re-run: it never overwrites data\ nor an existing certificate.
param(
    [string]$Build = (Join-Path $PSScriptRoot '..\race-ball\Build\Windows'),
    [int]$ValidDays = 1095,
    # Authority token of the Race Ball API, stored with DPAPI for -Storage remote.
    [string]$ApiSecrets = (Join-Path $PSScriptRoot '..\race-ball-api\.local\dev-secrets.json')
)
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:LOCALAPPDATA 'RaceBallServer'
$app = Join-Path $root 'app'
$data = Join-Path $root 'data'
$cert = Join-Path $root 'cert'
$openssl = 'C:\Program Files\Git\mingw64\bin\openssl.exe'

# OpenSSL writes progress to stderr; Windows PowerShell 5.1 would treat that as an error.
function Invoke-OpenSsl {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & $openssl @args 2>&1 | Out-Null; $code = $LASTEXITCODE }
    finally { $ErrorActionPreference = $previous }
    if ($code -ne 0) { throw "openssl $($args[0]) failed with code $code" }
}

if (Get-Process RaceBall -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$app*" }) {
    throw 'A Race Ball server from this folder is running. Stop it before reinstalling the app.'
}
New-Item -ItemType Directory -Force $root, $data, $cert | Out-Null

# 1. Player build (same revision for server and clients). The backup folder is not part of the game.
$build = (Resolve-Path $Build).Path
if (-not (Test-Path (Join-Path $build 'RaceBall.exe'))) { throw "RaceBall.exe not found in $build" }
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
New-Item -ItemType Directory -Force $app | Out-Null
Get-ChildItem $build | Where-Object Name -notlike '*BackUpThisFolder*' | Copy-Item -Destination $app -Recurse
# The server never needs a client deployment file.
Remove-Item (Join-Path $app 'RaceBall_Data\StreamingAssets\RaceBallServer.json') -ErrorAction SilentlyContinue
Write-Output "App copied: $app"

# 2. Certificate: PFX with private key for the server, DER public certificate for the fingerprint.
$pfx = Join-Path $cert 'raceball.pfx'
$der = Join-Path $cert 'raceball-cert.der'
$secretFile = Join-Path $cert 'pfx-password.dpapi'
if (-not (Test-Path $pfx)) {
    $bytes = New-Object byte[] 24
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $password = [Convert]::ToBase64String($bytes)
    $key = Join-Path $cert 'raceball-key.pem'
    $pem = Join-Path $cert 'raceball-cert.pem'
    Get-ChildItem $cert -Filter 'raceball-*' | Remove-Item -Force   # leftovers of an interrupted run
    Invoke-OpenSsl req -x509 -newkey rsa:2048 -sha256 -days $ValidDays -noenc -subj '/CN=RaceBall-Server' -keyout $key -out $pem
    # Same PKCS#12 export the README documents for the Mono runtime of the Player.
    $env:RB_PFX_PASS = $password
    try { Invoke-OpenSsl pkcs12 -export -inkey $key -in $pem -out $pfx -passout env:RB_PFX_PASS -keypbe PBE-SHA1-3DES -certpbe PBE-SHA1-3DES -macalg sha1 }
    finally { Remove-Item Env:RB_PFX_PASS }
    Invoke-OpenSsl x509 -in $pem -outform DER -out $der
    Remove-Item $key -Force   # the private key now lives only inside the PFX
    # DPAPI: only this Windows account on this PC can decrypt the password.
    ConvertTo-SecureString $password -AsPlainText -Force | ConvertFrom-SecureString | Set-Content $secretFile
    Remove-Variable password
    Write-Output 'New certificate generated.'
} else { Write-Output 'Existing certificate kept.' }
$fingerprint = (Get-FileHash $der -Algorithm SHA256).Hash
Set-Content (Join-Path $cert 'certificate-sha256.txt') $fingerprint
Write-Output "Certificate SHA-256: $fingerprint"

# 3. API authority token (never printed; only this Windows account can decrypt it).
if (Test-Path $ApiSecrets) {
    $token = (Get-Content $ApiSecrets -Raw | ConvertFrom-Json).devAuthorityToken
    if ($token -notmatch '^[0-9a-fA-F]{64}$') { throw 'devAuthorityToken in the API secrets is not a 64-hex token.' }
    ConvertTo-SecureString $token -AsPlainText -Force | ConvertFrom-SecureString | Set-Content (Join-Path $cert 'api-token.dpapi')
    Remove-Variable token
    Write-Output 'API authority token stored (DPAPI).'
} else { Write-Output "No API secrets at $ApiSecrets; -Storage remote will not be available." }

# 4. Launcher.
Copy-Item (Join-Path $PSScriptRoot 'Start-RaceBall.ps1') (Join-Path $root 'Start-RaceBall.ps1') -Force
Write-Output "Launcher: $(Join-Path $root 'Start-RaceBall.ps1')"
Write-Output 'INSTALL DONE'
