# End-to-end test of the Netcode for GameObjects multiplayer on this PC, without touching the installed server:
# starts a throw-away dedicated server (isolated data, UDP port 27787) and three autopilot players
# (RACE_BALL_AUTOPILOT=queue) that join Global Ranking, race the four heats and leave. Only the processes started
# here are stopped at the end.
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\server-host\Test-Netcode.ps1
#   ... -Storage remote   also delivers the tournament to the Race Ball API (PostgreSQL and API must be running)
param(
    [string]$Build = (Join-Path $PSScriptRoot '..\race-ball\Build\Windows'),
    [int]$Port = 27787,
    [ValidateSet('local', 'remote')] [string]$Storage = 'local',
    [string]$ApiUrl = 'http://127.0.0.1:5080/',
    [int]$TimeoutMinutes = 30,
    # Seconds per heat (90-600). A full lap of the autopilot takes about two to three minutes.
    [int]$RaceLimit = 90
)
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:LOCALAPPDATA 'RaceBallServer'
$cert = Join-Path $root 'cert'
$exe = Join-Path (Resolve-Path $Build).Path 'RaceBall.exe'
$work = Join-Path $root 'netcode-test'
foreach ($required in $exe, (Join-Path $cert 'raceball.pfx'), (Join-Path $cert 'pfx-password.dpapi'), (Join-Path $cert 'raceball-cert.pem')) {
    if (-not (Test-Path $required)) { throw "Missing $required (build the game and run Install-RaceBallServer.ps1 first)." }
}
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $work 'data') | Out-Null

function Read-Dpapi([string]$file) {
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR((Get-Content $file | ConvertTo-SecureString))
    try { [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}
function Set-Variables([hashtable]$values) { foreach ($k in $values.Keys) { Set-Item "Env:$k" $values[$k] } }
function Clear-Variables([hashtable]$values) { foreach ($k in $values.Keys) { Remove-Item "Env:$k" -ErrorAction SilentlyContinue } }

$serverLog = Join-Path $work 'server.log'
$serverVars = @{
    RACE_BALL_ENV = 'production'; RACE_BALL_SERVER = '1'; RACE_BALL_BIND = '127.0.0.1'; RACE_BALL_PORT = "$Port"
    RACE_BALL_SERVER_DATA = (Join-Path $work 'data'); RACE_BALL_CERTIFICATE = (Join-Path $cert 'raceball.pfx')
    RACE_BALL_CERTIFICATE_PASSWORD = (Read-Dpapi (Join-Path $cert 'pfx-password.dpapi')); RACE_BALL_STORAGE = $Storage
    RACE_BALL_RACE_LIMIT = "$RaceLimit"; RACE_BALL_FINISH_GRACE = '15'; RACE_BALL_VOTE_SECONDS = '8'
}
if ($Storage -eq 'remote') { $serverVars.RACE_BALL_API_URL = $ApiUrl; $serverVars.RACE_BALL_API_TOKEN = (Read-Dpapi (Join-Path $cert 'api-token.dpapi')) }
$started = @()
try {
    Set-Variables $serverVars
    try { $server = Start-Process $exe -ArgumentList '-batchmode', '-nographics', '-logFile', "`"$serverLog`"" -WindowStyle Hidden -PassThru }
    finally { Clear-Variables $serverVars }
    $started += $server
    $deadline = (Get-Date).AddSeconds(60)
    while (-not ((Test-Path $serverLog) -and (Select-String $serverLog -Pattern 'RACE BALL AUTHORITY LISTENING' -Quiet))) {
        if ($server.HasExited -or (Get-Date) -gt $deadline) { throw "The test server did not start. See $serverLog" }
        Start-Sleep -Milliseconds 500
    }
    Write-Output ((Select-String $serverLog -Pattern 'RACE BALL AUTHORITY LISTENING[^\r\n]*').Matches[0].Value + " (test PID $($server.Id))")

    # The test server starts with empty data, so each run uses new player identities (Probe 1-HHmmss, ...):
    # identity tokens saved by an earlier run belong to a server that no longer exists.
    $run = Get-Date -Format 'HHmmss'
    $clients = foreach ($i in 1..3) {
        $vars = @{ RACE_BALL_ENV = 'production'; RACE_BALL_AUTOPILOT = 'queue'; RACE_BALL_IDENTITY = "$i-$run"
            RACE_BALL_ENDPOINT = "127.0.0.1:$Port"; RACE_BALL_SERVER_CERTIFICATE = (Join-Path $cert 'raceball-cert.pem') }
        Set-Variables $vars
        try { Start-Process $exe -ArgumentList '-batchmode', '-nographics', '-logFile', "`"$(Join-Path $work "player$i.log")`"" -WindowStyle Hidden -PassThru }
        finally { Clear-Variables $vars }
        Start-Sleep -Seconds 2
    }
    $started += $clients
    Write-Output "3 autopilot players started (PIDs $(($clients | ForEach-Object Id) -join ', ')). Racing four heats..."
    $deadline = (Get-Date).AddMinutes($TimeoutMinutes)
    while (($clients | Where-Object { -not $_.HasExited }) -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 5 }

    foreach ($i in 1..3) {
        $client = $clients[$i - 1]
        $code = if ($client.HasExited) { $client.ExitCode } else { 'still running (timeout)' }
        Write-Output "--- player $i exit: $code"
        Select-String (Join-Path $work "player$i.log") -Pattern 'RACE BALL AUTOPILOT (?!POSE)' | ForEach-Object { '  ' + $_.Line }
    }
    Write-Output '--- server'
    Select-String $serverLog -Pattern 'RACE BALL|Exception|error' | Select-Object -Last 12 | ForEach-Object { '  ' + $_.Line }
    # Movement proof: every player received motion frames and its marble, steered through Netcode, passed a checkpoint.
    $moved = 0
    foreach ($i in 1..3) {
        $poses = Select-String (Join-Path $work "player$i.log") -Pattern 'AUTOPILOT POSE heat \d+ checkpoint (\d+)/\d+ .* motion frames (\d+)'
        $best = ($poses | ForEach-Object { [int]$_.Matches[0].Groups[1].Value } | Measure-Object -Maximum).Maximum
        $frames = ($poses | ForEach-Object { [int]$_.Matches[0].Groups[2].Value } | Measure-Object -Maximum).Maximum
        Write-Output "player $i`: best checkpoint $best, motion frames $frames"
        if ($best -ge 1 -and $frames -ge 100) { $moved++ }
    }
    $ok = @($clients | Where-Object { $_.HasExited -and $_.ExitCode -eq 0 }).Count -eq 3 -and $moved -eq 3
    Write-Output ($(if ($ok) { 'NETCODE TEST PASSED: three players raced a Global Ranking tournament through Netcode.' } else { 'NETCODE TEST FAILED' }))
}
finally {
    foreach ($process in $started) { if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id -Force } }
    Write-Output "Test processes stopped. Logs: $work"
}
