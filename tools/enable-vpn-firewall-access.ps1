#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Allows RDP (TCP 3389) and ICMPv4 ping from a TP-Link Deco OpenVPN subnet
    (default 10.8.0.0/24) to this machine on the Private Windows Firewall profile.
#>
[CmdletBinding()]
param(
    [string]$VpnSubnet = '10.8.0.0/24',
    [switch]$Remove
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$rdpRuleName = 'DetectorIoT - Allow RDP from VPN Subnet'
$icmpRuleName = 'DetectorIoT - Allow ICMPv4 Ping from VPN Subnet'

if ($Remove) {
    foreach ($name in @($rdpRuleName, $icmpRuleName)) {
        $existing = Get-NetFirewallRule -DisplayName $name -ErrorAction SilentlyContinue
        if ($existing) {
            $existing | Remove-NetFirewallRule
            Write-Host "Regla eliminada: $name" -ForegroundColor Yellow
        } else {
            Write-Host "Regla no encontrada: $name" -ForegroundColor DarkGray
        }
    }
    return
}

# Validate IPv4 CIDR syntax (e.g. 10.8.0.0/24)
if ($VpnSubnet -notmatch '^\d{1,3}(\.\d{1,3}){3}/\d{1,2}$') {
    throw "Subred VPN invalida: '$VpnSubnet'. Usa formato CIDR, por ejemplo: 10.8.0.0/24"
}

Write-Host "=== Configurando Firewall de Windows para acceso VPN ($VpnSubnet) ===" -ForegroundColor Cyan

# Ensure idempotent RDP rule
$existingRdp = Get-NetFirewallRule -DisplayName $rdpRuleName -ErrorAction SilentlyContinue
if ($existingRdp) {
    $existingRdp | Remove-NetFirewallRule
}
New-NetFirewallRule `
    -DisplayName $rdpRuleName `
    -Direction Inbound `
    -Action Allow `
    -Protocol TCP `
    -LocalPort 3389 `
    -RemoteAddress $VpnSubnet `
    -Profile Private `
    -Description "Allows Remote Desktop from OpenVPN client subnet $VpnSubnet." | Out-Null
Write-Host "[OK] Regla creada/actualizada: $rdpRuleName (TCP 3389 desde $VpnSubnet)" -ForegroundColor Green

# Ensure idempotent ICMPv4 Echo Request rule
$existingIcmp = Get-NetFirewallRule -DisplayName $icmpRuleName -ErrorAction SilentlyContinue
if ($existingIcmp) {
    $existingIcmp | Remove-NetFirewallRule
}
New-NetFirewallRule `
    -DisplayName $icmpRuleName `
    -Direction Inbound `
    -Action Allow `
    -Protocol ICMPv4 `
    -IcmpType 8 `
    -RemoteAddress $VpnSubnet `
    -Profile Private `
    -Description "Allows ICMPv4 ping from OpenVPN client subnet $VpnSubnet." | Out-Null
Write-Host "[OK] Regla creada/actualizada: $icmpRuleName (ICMPv4 Echo desde $VpnSubnet)" -ForegroundColor Green

# Inspect RDP status
$tsReg = Get-ItemProperty -Path 'HKLM:\System\CurrentControlSet\Control\Terminal Server' -Name 'fDenyTSConnections' -ErrorAction SilentlyContinue
$rdpEnabled = ($null -ne $tsReg) -and ($tsReg.fDenyTSConnections -eq 0)
$rdpListening = [bool](Get-NetTCPConnection -LocalPort 3389 -State Listen -ErrorAction SilentlyContinue)

Write-Host ""
Write-Host "=== Diagnostico RDP y red local ===" -ForegroundColor Cyan
Write-Host "RDP habilitado en registro : $rdpEnabled"
Write-Host "Puerto TCP 3389 escuchando : $rdpListening"

$netConfig = Get-NetIPConfiguration | Where-Object { $null -ne $_.IPv4DefaultGateway } | Select-Object -First 1
if ($netConfig) {
    $ipv4 = $netConfig.IPv4Address | Select-Object -First 1
    $gw = $netConfig.IPv4DefaultGateway | Select-Object -First 1
    Write-Host "Interfaz principal         : $($netConfig.InterfaceAlias)"
    Write-Host "IP / Prefijo               : $($ipv4.IPAddress)/$($ipv4.PrefixLength)"
    Write-Host "Gateway local              : $($gw.NextHop)"
}

Write-Host ""
Write-Host "=== Checklist en Deco / Modem ISP ===" -ForegroundColor Yellow
Write-Host "1. En App Deco -> Mas -> Avanzado -> Servidor VPN -> OpenVPN:"
Write-Host "   - Acceso de cliente: 'Red domestica unicamente' o 'Internet y red domestica'."
Write-Host "   - Verifica que el rango VPN coincida con '$VpnSubnet' (si es distinto, re-ejecuta con -VpnSubnet '<rango>')."
Write-Host "2. Si hay doble NAT (192.168.68.1 -> 192.168.100.1):"
Write-Host "   - En 192.168.100.1 reenvia TCP 1024 hacia la IP WAN del Deco (192.168.100.x), o ponelo en modo Bridge."
Write-Host "3. Recorda que el puerto 5055 de DetectorIotService escucha solo en 127.0.0.1 por seguridad."
