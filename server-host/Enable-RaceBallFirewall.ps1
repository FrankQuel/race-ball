# Run ONCE in an ADMINISTRATOR PowerShell on the server PC:
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\server-host\Enable-RaceBallFirewall.ps1
# Allows Netcode for GameObjects traffic (UDP 27777) into the installed Race Ball server, only from Tailscale
# addresses (100.64.0.0/10). Players of other networks never reach it. Remove it with:
#   Remove-NetFirewallRule -DisplayName 'Race Ball server (Tailscale UDP)'
param([int]$Port = 27777)
$ErrorActionPreference = 'Stop'
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Open PowerShell as administrator and run this script again.' }
$exe = Join-Path $env:LOCALAPPDATA 'RaceBallServer\app\RaceBall.exe'
$name = 'Race Ball server (Tailscale UDP)'
Get-NetFirewallRule -DisplayName $name -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -DisplayName $name -Direction Inbound -Action Allow -Protocol UDP -LocalPort $Port `
    -RemoteAddress '100.64.0.0/10' -Program $exe -Profile Any | Out-Null
Write-Output "Firewall rule '$name' created: UDP $Port from Tailscale (100.64.0.0/10) to $exe"
