#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [string]$ServiceName = 'DetectorIotService',
    [string]$InstallDir = 'C:\Program Files\DetectorIot'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Write-Host "Deteniendo Tray Icon..." -ForegroundColor Yellow
Get-Process -Name 'DetectorIot.Tray' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

$shortcutPath = Join-Path ([Environment]::GetFolderPath('Startup')) 'DetectorIot.Tray.lnk'
if (Test-Path $shortcutPath) {
    Remove-Item $shortcutPath -Force
}

$existingSvc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existingSvc) {
    Write-Host "Deteniendo y eliminando servicio $ServiceName..." -ForegroundColor Yellow
    Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue
    sc.exe delete $ServiceName | Out-Null
}

Write-Host "Servicio y acceso directo de bandeja eliminados." -ForegroundColor Green
Write-Host "Nota: si deseas borrar tambien los binarios y la DB SQLite, elimina manualmente: $InstallDir" -ForegroundColor DarkGray
