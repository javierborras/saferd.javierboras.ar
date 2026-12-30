<#
.SYNOPSIS
    Sends Wake-on-LAN Magic Packets to JAVIDESK on the local /22 network.
#>
[CmdletBinding()]
param(
    [string]$Mac = '04-0E-3C-17-D0-84',
    [string]$Broadcast = '192.168.71.255',
    [int]$Port = 9,
    [int]$Bursts = 3
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$parts = @($Mac.Trim() -split '[-:]' | Where-Object { $_ -ne '' })
if ($parts.Count -ne 6 -or ($parts | Where-Object { $_ -notmatch '^[0-9A-Fa-f]{2}$' })) {
    throw "Direccion MAC invalida: '$Mac'. Usa formato 04-0E-3C-17-D0-84 o 04:0E:3C:17:D0:84."
}

$safePort = [Math]::Min([Math]::Max($Port, 1), 65535)
$safeBursts = [Math]::Min([Math]::Max($Bursts, 1), 5)

$macBytes = [byte[]]($parts | ForEach-Object { [Convert]::ToByte($_, 16) })
$normalizedMac = ($macBytes | ForEach-Object { $_.ToString('X2') }) -join '-'

[byte[]]$packet = @(0xFF) * 6 + ($macBytes * 16)

$targets = @($Broadcast.Trim(), '255.255.255.255') | Where-Object { $_ -ne '' } | Select-Object -Unique

$udp = New-Object System.Net.Sockets.UdpClient
try {
    $udp.EnableBroadcast = $true
    for ($round = 1; $round -le $safeBursts; $round++) {
        foreach ($target in $targets) {
            [void]$udp.Send($packet, $packet.Length, $target, $safePort)
        }
        if ($round -lt $safeBursts) {
            Start-Sleep -Milliseconds 120
        }
    }
} finally {
    $udp.Close()
}

Write-Host "Magic Packet enviado ($safeBursts x) a $normalizedMac -> $($targets -join ', '):$safePort" -ForegroundColor Green
