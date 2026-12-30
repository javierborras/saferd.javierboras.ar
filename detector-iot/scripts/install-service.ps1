#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Compila, publica e instala DetectorIotService (Windows Service) y DetectorIot.Tray (icono en bandeja al iniciar sesion).
#>
[CmdletBinding()]
param(
    [string]$InstallDir = 'C:\Program Files\DetectorIot',
    [string]$ServiceName = 'DetectorIotService',
    [switch]$NoLaunchTray
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$serviceDir = Join-Path $InstallDir 'service'
$trayDir = Join-Path $InstallDir 'tray'

Write-Host "=== Instalando Detector IoT en $InstallDir ===" -ForegroundColor Cyan

# 1. Detener instancias previas si existen
$existingSvc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existingSvc) {
    Write-Host "Deteniendo servicio existente $ServiceName..." -ForegroundColor Yellow
    Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue
}
Get-Process -Name 'DetectorIot.Tray' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 1

# 2. Publicar Service y Tray
New-Item -ItemType Directory -Path $serviceDir -Force | Out-Null
New-Item -ItemType Directory -Path $trayDir -Force | Out-Null

Write-Host "Publicando DetectorIot.Service..." -ForegroundColor Cyan
dotnet publish (Join-Path $repoRoot 'src\DetectorIot.Service\DetectorIot.Service.csproj') -c Release -o $serviceDir --no-self-contained

# Copiar secretos locales si existen en el repo
$localCfg = Join-Path $repoRoot 'src\DetectorIot.Service\appsettings.Local.json'
if (Test-Path $localCfg) {
    Copy-Item $localCfg (Join-Path $serviceDir 'appsettings.Local.json') -Force
}

$envFile = Join-Path (Split-Path -Parent $repoRoot) '.env'
if (-not (Test-Path $envFile)) {
    $envFile = Join-Path $repoRoot '.env'
}
if (Test-Path $envFile) {
    Copy-Item $envFile (Join-Path $serviceDir '.env') -Force
}

Write-Host "Publicando DetectorIot.Tray..." -ForegroundColor Cyan
dotnet publish (Join-Path $repoRoot 'src\DetectorIot.Tray\DetectorIot.Tray.csproj') -c Release -o $trayDir --no-self-contained

# 3. Crear/actualizar Windows Service
$exePath = Join-Path $serviceDir 'DetectorIot.Service.exe'
if ($existingSvc) {
    sc.exe config $ServiceName binPath= "`"$exePath`"" start= auto | Out-Null
} else {
    New-Service -Name $ServiceName `
        -BinaryPathName "`"$exePath`"" `
        -DisplayName 'Detector IoT - Monitor de Energia LAN' `
        -Description 'Monitorea canarios IoT en la LAN en cascada y alerta cortes de luz por correo.' `
        -StartupType Automatic | Out-Null
}

# Configurar recuperacion automatica ante fallos
sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/15000/restart/60000 | Out-Null

Write-Host "Iniciando servicio $ServiceName..." -ForegroundColor Green
Start-Service -Name $ServiceName

# 4. Crear acceso directo del Tray Icon en Inicio de Windows (Startup) y lanzarlo ahora
$startupDir = [Environment]::GetFolderPath('Startup')
$shortcutPath = Join-Path $startupDir 'DetectorIot.Tray.lnk'
$trayExe = Join-Path $trayDir 'DetectorIot.Tray.exe'

$ws = New-Object -ComObject WScript.Shell
$sc = $ws.CreateShortcut($shortcutPath)
$sc.TargetPath = $trayExe
$sc.WorkingDirectory = $trayDir
$sc.Description = 'Icono de bandeja para Detector IoT'
$sc.Save()

if (-not $NoLaunchTray) {
    Start-Process -FilePath $trayExe -WorkingDirectory $trayDir
}

Write-Host ""
Write-Host "Instalacion completa!" -ForegroundColor Green
Write-Host "  - Servicio Windows : $ServiceName (Automatico)"
Write-Host "  - Dashboard Web    : http://127.0.0.1:5055"
Write-Host "  - Tray Icon        : Activo en la bandeja del sistema (con autoarranque)"
