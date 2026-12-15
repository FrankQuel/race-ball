# Read-only inspection of this PC before installing the Race Ball dedicated server.
$root = Join-Path $env:LOCALAPPDATA 'RaceBallServer'
Write-Output "PowerShell: $($PSVersionTable.PSVersion)"
Write-Output "RaceBallServer folder exists: $(Test-Path $root)"
if (Test-Path $root) { Get-ChildItem $root -Force | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize | Out-String | Write-Output }
Write-Output "UDP 27777 endpoints (Netcode game server):"
Get-NetUDPEndpoint -LocalPort 27777 -ErrorAction SilentlyContinue | Select-Object LocalAddress, LocalPort, OwningProcess | Format-Table | Out-String | Write-Output
Write-Output "--- tailscale status"
& tailscale status 2>&1 | Select-Object -First 15
Write-Output "--- tailscale serve status"
& tailscale serve status 2>&1 | Select-Object -First 20
Write-Output "--- tailscale DNS name"
try { (& tailscale status --json | ConvertFrom-Json).Self.DNSName } catch { Write-Output "unavailable: $($_.Exception.Message)" }
Write-Output "INSPECTION DONE"
