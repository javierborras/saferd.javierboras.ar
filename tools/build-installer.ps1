#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root ('artifacts/' + [guid]::NewGuid())
$payload = Join-Path $artifacts 'payload'
$setupOut = Join-Path $artifacts 'setup'

Write-Host "Compilando SafeRD ($Configuration, $Runtime)..." -ForegroundColor Cyan


New-Item -ItemType Directory -Path $payload, $setupOut -Force | Out-Null

dotnet publish (Join-Path $root 'src\SafeRD.Host\SafeRD.Host.csproj') `
    -c $Configuration -r $Runtime --self-contained true -o $payload
if ($LASTEXITCODE -ne 0) { throw 'Falló publish de SafeRD.Host' }

dotnet publish (Join-Path $root 'tools\PortWatch.Setup\PortWatch.Setup.csproj') `
    -c $Configuration -r $Runtime --self-contained true -o $setupOut
if ($LASTEXITCODE -ne 0) { throw 'Falló publish de PortWatch.Setup' }

$setupPayload = Join-Path $setupOut 'payload'
Copy-Item $payload $setupPayload -Recurse

$installer = Join-Path $setupOut 'PortWatch.Setup.exe'
Write-Host ""
Write-Host "Instalador listo:" -ForegroundColor Green
Write-Host "  $installer"
Write-Host "Ejecutar como Administrador. Detener los servicios anteriores y revisar la configuración antes del corte."
