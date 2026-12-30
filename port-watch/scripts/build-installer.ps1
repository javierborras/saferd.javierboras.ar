#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$payload = Join-Path $artifacts 'payload'
$setupOut = Join-Path $artifacts 'setup'

Write-Host "Compilando Port Watch ($Configuration, $Runtime)..." -ForegroundColor Cyan

if (Test-Path $artifacts) {
    Remove-Item $artifacts -Recurse -Force
}

New-Item -ItemType Directory -Path $payload, $setupOut -Force | Out-Null

dotnet publish (Join-Path $root 'src\PortWatch.Service\PortWatch.Service.csproj') `
    -c $Configuration -r $Runtime --self-contained true -o $payload
if ($LASTEXITCODE -ne 0) { throw 'Falló publish de PortWatch.Service' }

dotnet publish (Join-Path $root 'src\PortWatch.Setup\PortWatch.Setup.csproj') `
    -c $Configuration -r $Runtime --self-contained true -o $setupOut
if ($LASTEXITCODE -ne 0) { throw 'Falló publish de PortWatch.Setup' }

$setupPayload = Join-Path $setupOut 'payload'
if (Test-Path $setupPayload) {
    Remove-Item $setupPayload -Recurse -Force
}
Copy-Item $payload $setupPayload -Recurse

$installer = Join-Path $setupOut 'PortWatch.Setup.exe'
Write-Host ""
Write-Host "Instalador listo:" -ForegroundColor Green
Write-Host "  $installer"
Write-Host "Ejecutar como Administrador. El servicio puede banear IPs en Windows Firewall. No toca router ni VPN."
