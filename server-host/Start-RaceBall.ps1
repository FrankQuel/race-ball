# Starts the Race Ball dedicated server in the background (PRODUCTION).
# Works in Windows PowerShell 5.1 and PowerShell 7:
#   powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\RaceBallServer\Start-RaceBall.ps1" -Storage remote
# -Storage local  : ranking only in data\raceball-authority.json (default of the migration guide).
# -Storage remote : the same local journal plus delivery to the Race Ball API (PostgreSQL); needs cert\api-token.dpapi.
# -Bind tailscale : listen on this PC's Tailscale IPv4 so players of the tailnet can connect (UDP, DTLS).
#                   The default 127.0.0.1 only accepts players on this same PC.
# -DataPath / -Port / -LogFile allow an isolated test instance next to the real one.
# Netcode for GameObjects (Unity Transport) uses UDP: the port is a UDP port.
param(
    [string]$DataPath,
    [int]$Port = 27777,
    [string]$Bind = '127.0.0.1',
    [string]$LogFile,
    [ValidateSet('local', 'remote')] [string]$Storage = 'local',
    [string]$ApiUrl = 'http://127.0.0.1:5080/'
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not $DataPath) { $DataPath = Join-Path $root 'data' }
if (-not $LogFile) { $LogFile = Join-Path $root 'server.log' }
$exe = Join-Path $root 'app\RaceBall.exe'
$pfx = Join-Path $root 'cert\raceball.pfx'
$secretFile = Join-Path $root 'cert\pfx-password.dpapi'
$tokenFile = Join-Path $root 'cert\api-token.dpapi'
$requiredFiles = @($exe, $pfx, $secretFile)
if ($Storage -eq 'remote') { $requiredFiles += $tokenFile }
foreach ($required in $requiredFiles) { if (-not (Test-Path $required)) { throw "Missing $required. Run Install-RaceBallServer.ps1 first." } }

if ($Bind -eq 'tailscale') {
    $Bind = (& tailscale ip -4 2>$null | Select-Object -First 1)
    if (-not $Bind -or $Bind -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw 'Tailscale is not connected: no Tailscale IPv4 address for -Bind tailscale.' }
}

# Never duplicate the server or touch another program's port (UDP, the Netcode transport).
$listener = Get-NetUDPEndpoint -LocalPort $Port -ErrorAction SilentlyContinue | Select-Object -First 1
if ($listener) {
    $owner = Get-Process -Id $listener.OwningProcess -ErrorAction SilentlyContinue
    if ($owner -and $owner.Path -eq $exe) { Write-Output "Race Ball server already listening on $($listener.LocalAddress):$Port UDP (PID $($owner.Id))."; exit 0 }
    throw "UDP port $Port is used by another program ($($owner.ProcessName) PID $($listener.OwningProcess))."
}

New-Item -ItemType Directory -Force $DataPath | Out-Null
$secure = Get-Content $secretFile | ConvertTo-SecureString
$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
try {
    # The child process inherits these variables; they are cleared from this shell afterwards.
    $env:RACE_BALL_ENV = 'production'
    $env:RACE_BALL_STORAGE = $Storage
    if ($Storage -eq 'remote') {
        $env:RACE_BALL_API_URL = $ApiUrl
        $tokenBstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR((Get-Content $tokenFile | ConvertTo-SecureString))
        try { $env:RACE_BALL_API_TOKEN = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($tokenBstr) }
        finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($tokenBstr) }
    }
    $env:RACE_BALL_SERVER = '1'
    $env:RACE_BALL_BIND = $Bind
    $env:RACE_BALL_PORT = "$Port"
    $env:RACE_BALL_SERVER_DATA = (Resolve-Path $DataPath).Path
    $env:RACE_BALL_CERTIFICATE = $pfx
    $env:RACE_BALL_CERTIFICATE_PASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
    # Unity rewrites the log on start; keep the previous run next to it.
    if (Test-Path $LogFile) { Move-Item $LogFile ([IO.Path]::ChangeExtension($LogFile, '.previous.log')) -Force }
    $process = Start-Process $exe -ArgumentList '-batchmode', '-nographics', '-logFile', "`"$LogFile`"" -WindowStyle Hidden -PassThru
}
finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    foreach ($name in 'RACE_BALL_API_TOKEN', 'RACE_BALL_API_URL', 'RACE_BALL_CERTIFICATE_PASSWORD', 'RACE_BALL_CERTIFICATE', 'RACE_BALL_SERVER_DATA', 'RACE_BALL_PORT', 'RACE_BALL_BIND', 'RACE_BALL_SERVER', 'RACE_BALL_STORAGE', 'RACE_BALL_ENV') {
        Remove-Item "Env:$name" -ErrorAction SilentlyContinue
    }
}

$deadline = (Get-Date).AddSeconds(60)
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 500
    if ($process.HasExited) { throw "The server exited with code $($process.ExitCode). See $LogFile" }
    if (Test-Path $LogFile) {
        $text = Get-Content $LogFile -Raw
        if ($text -match 'RACE BALL AUTHORITY LISTENING[^\r\n]*') {
            Write-Output "$($Matches[0]) (PID $($process.Id), storage $Storage)"
            Write-Output "Log: $LogFile"
            exit 0
        }
    }
}
throw "The server did not report LISTENING within 60 s. See $LogFile"
