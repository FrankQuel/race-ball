# Read-only status of the Race Ball system on this PC: PostgreSQL, API, dedicated server and Tailscale.
$root = Join-Path $env:LOCALAPPDATA 'RaceBallServer'
$exe = Join-Path $root 'app\RaceBall.exe'
function Show-Port([int]$port, [string]$label) {
    $listener = Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $listener) { return "{0,-22} OFF (port {1} not listening)" -f $label, $port }
    $owner = Get-Process -Id $listener.OwningProcess -ErrorAction SilentlyContinue
    "{0,-22} ON  {1}:{2}  PID {3} ({4})" -f $label, $listener.LocalAddress, $port, $owner.Id, $owner.ProcessName
}
Show-Port 55432 'PostgreSQL'
Show-Port 5080 'API'
$game = Get-NetUDPEndpoint -LocalPort 27777 -ErrorAction SilentlyContinue | Select-Object -First 1
if ($game) {
    $owner = Get-Process -Id $game.OwningProcess -ErrorAction SilentlyContinue
    "{0,-22} ON  {1}:27777 UDP  PID {2} ({3})" -f 'Game server', $game.LocalAddress, $owner.Id, $owner.ProcessName
    Write-Output "Game server is the installed instance: $($owner.Path -eq $exe)"
} else { "{0,-22} OFF (UDP port 27777 not open)" -f 'Game server' }
try { Write-Output ('API health            ' + (Invoke-WebRequest http://127.0.0.1:5080/health -UseBasicParsing -TimeoutSec 5).Content) }
catch { Write-Output 'API health            unavailable' }
$outbox = Join-Path $root 'data\raceball-authority-outbox.json'
if (Test-Path $outbox) {
    $o = Get-Content $outbox -Raw | ConvertFrom-Json
    Write-Output ("Outbox to the API:    {0} pending, {1} rejected" -f @($o.entries).Count, @($o.rejected).Count)
}
Write-Output '--- server.log'
Select-String -Path (Join-Path $root 'server.log') -Pattern 'RACE BALL|Exception|failed|rejected' -ErrorAction SilentlyContinue | Select-Object -Last 5 | ForEach-Object { '  ' + $_.Line }
Write-Output '--- tailscale serve'
& tailscale serve status 2>&1 | Select-String '8443'
Write-Output "Tailscale IPv4 (players connect to this address, UDP 27777): $(& tailscale ip -4 2>$null | Select-Object -First 1)"
Write-Output '--- firewall'
Get-NetFirewallRule -DisplayName 'Race Ball server (Tailscale UDP)' -ErrorAction SilentlyContinue | Select-Object -First 1 | ForEach-Object { "  rule present, enabled: $($_.Enabled)" }
