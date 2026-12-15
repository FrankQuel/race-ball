# Protocol probe for a Race Ball dedicated server: TLS 1.2 pinned to the certificate SHA-256, then the same
# length-prefixed JSON frames as TlsSessionLink (protocol 7).
#   -Mode board  : hello + Global Ranking board
#   -Mode queue  : one driver enters the Global Ranking waiting room, then leaves
#   -Mode queue3 : three drivers queue; the third must start loading automatically (use an isolated instance)
param(
    [Parameter(Mandatory)] [string]$Endpoint,
    [Parameter(Mandatory)] [string]$Fingerprint,
    [ValidateSet('board', 'queue', 'queue3')] [string]$Mode = 'board'
)
$ErrorActionPreference = 'Stop'
$separator = $Endpoint.LastIndexOf(':')
$hostName = $Endpoint.Substring(0, $separator)
$port = [int]$Endpoint.Substring($separator + 1)
$pin = $Fingerprint.Replace(':', '').Replace('-', '').Trim()

function Connect-Driver([string]$name) {
    $tcp = New-Object Net.Sockets.TcpClient
    if (-not $tcp.ConnectAsync($hostName, $port).Wait(7000)) { throw "TCP connection to $Endpoint timed out." }
    $validate = [Net.Security.RemoteCertificateValidationCallback] {
        param($sender, $certificate, $chain, $errors)
        if ($null -eq $certificate) { return $false }
        $sha = [Security.Cryptography.SHA256]::Create()
        $actual = [BitConverter]::ToString($sha.ComputeHash($certificate.GetRawCertData())).Replace('-', '')
        return $actual -eq $pin
    }
    $ssl = New-Object Net.Security.SslStream($tcp.GetStream(), $false, $validate)
    $ssl.ReadTimeout = 10000
    $ssl.AuthenticateAsClient($hostName, $null, [Security.Authentication.SslProtocols]::Tls12, $false)
    $driver = [pscustomobject]@{ Name = $name; Tcp = $tcp; Ssl = $ssl; Id = '' }
    Send-Frame $driver @{ version = 7; type = 'hello'; name = $name; token = ''; requestClock = 0 }
    $welcome = Read-Until $driver { param($m) $m.type -in 'welcome', 'error' }
    if ($welcome.type -ne 'welcome') { throw "Server refused $name`: $($welcome.error)" }
    $driver.Id = $welcome.id
    return $driver
}

function Send-Frame($driver, [hashtable]$message) {
    $bytes = [Text.Encoding]::UTF8.GetBytes(($message | ConvertTo-Json -Compress))
    $header = [BitConverter]::GetBytes([Net.IPAddress]::HostToNetworkOrder([int]$bytes.Length))
    $driver.Ssl.Write($header, 0, 4); $driver.Ssl.Write($bytes, 0, $bytes.Length); $driver.Ssl.Flush()
}

function Read-Exact($stream, [int]$count) {
    $buffer = New-Object byte[] $count; $offset = 0
    while ($offset -lt $count) {
        $read = $stream.Read($buffer, $offset, $count - $offset)
        if ($read -eq 0) { throw 'The server closed the connection.' }
        $offset += $read
    }
    return , $buffer
}

function Read-Until($driver, [scriptblock]$match, [int]$seconds = 15) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $length = [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32((Read-Exact $driver.Ssl 4), 0))
        if ($length -lt 2 -or $length -gt 65536) { throw "Invalid frame length $length" }
        $message = [Text.Encoding]::UTF8.GetString((Read-Exact $driver.Ssl $length)) | ConvertFrom-Json
        if ($message.type -eq 'error' -and $message.error) { Write-Output "  server says: $($message.error)" | Out-Host }
        if (& $match $message) { return $message }
    }
    throw 'Expected message not received in time.'
}

function Close-Driver($driver) {
    try { Send-Frame $driver @{ version = 7; type = 'leave' } } catch { }
    $driver.Ssl.Dispose(); $driver.Tcp.Close()
}

$phases = 'Lobby', 'Loading', 'Racing', 'Results', 'Closed', 'Awards', 'Vote'
$drivers = @()
try {
    $drivers += Connect-Driver 'Probe A'
    Write-Output "PASS: TLS pinned to $pin and protocol 7 welcome from $Endpoint (driver id $($drivers[0].Id))"

    if ($Mode -eq 'board') {
        Send-Frame $drivers[0] @{ version = 7; type = 'board' }
        $board = Read-Until $drivers[0] { param($m) $m.type -eq 'board' }
        Write-Output "PASS: Global Ranking board returned $(@($board.board).Count) row(s)"
    }
    else {
        $count = if ($Mode -eq 'queue3') { 3 } else { 1 }
        for ($i = 1; $i -lt $count; $i++) { $drivers += Connect-Driver ('Probe ' + [char](65 + $i)) }
        $last = $null
        foreach ($driver in $drivers) {
            Send-Frame $driver @{ version = 7; type = 'queue'; name = $driver.Name; value = 0; code = '' }
            $expected = [array]::IndexOf($drivers, $driver) + 1
            $last = Read-Until $driver { param($m) $m.type -eq 'room' -and $m.room.ranked -and @($m.room.players).Count -ge $expected }
            Write-Output ("PASS: {0} in the Global Ranking room: {1} driver(s), phase {2}" -f $driver.Name, @($last.room.players).Count, $phases[$last.room.phase])
        }
        if ($Mode -eq 'queue3') {
            $loading = Read-Until $drivers[0] { param($m) $m.type -eq 'room' -and $m.room.phase -ge 1 }
            Write-Output "PASS: the third driver starts the tournament automatically (phase $($phases[$loading.room.phase]), track $($loading.room.track))"
        }
        elseif ($phases[$last.room.phase] -ne 'Lobby') { throw 'A single driver should wait in the lobby.' }
    }
    Write-Output 'PROBE PASSED'
}
finally { foreach ($driver in $drivers) { Close-Driver $driver } }
