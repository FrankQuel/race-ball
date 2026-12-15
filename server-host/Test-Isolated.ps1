# Starts a throw-away server instance with isolated data on port 27787, runs the protocol probes
# (board, and three drivers queuing for Global Ranking) and stops only that instance.
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:LOCALAPPDATA 'RaceBallServer'
$testData = Join-Path $root 'test-data'
$fingerprint = (Get-Content (Join-Path $root 'cert\certificate-sha256.txt')).Trim()
$started = & (Join-Path $root 'Start-RaceBall.ps1') -DataPath $testData -Port 27787 -LogFile (Join-Path $root 'test-server.log')
$started | Write-Output
$processId = [int]([regex]::Match(($started -join ' '), 'PID (\d+)').Groups[1].Value)
try {
    & (Join-Path $PSScriptRoot 'Probe-RaceBall.ps1') -Endpoint '127.0.0.1:27787' -Fingerprint $fingerprint -Mode board
    & (Join-Path $PSScriptRoot 'Probe-RaceBall.ps1') -Endpoint '127.0.0.1:27787' -Fingerprint $fingerprint -Mode queue3
}
finally {
    Stop-Process -Id $processId -Force
    Write-Output "Isolated test instance (PID $processId) stopped."
    Select-String -Path (Join-Path $root 'test-server.log') -Pattern 'RACE BALL|Exception|error' | Select-Object -First 8 | ForEach-Object { '  log: ' + $_.Line }
}
