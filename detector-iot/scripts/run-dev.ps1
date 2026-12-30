<#
.SYNOPSIS
    Ejecuta DetectorIot.Service (consola) y DetectorIot.Tray en modo desarrollo sin instalar el servicio Windows.
#>
$repoRoot = Split-Path -Parent $PSScriptRoot

Write-Host "Compilando solucion..." -ForegroundColor Cyan
dotnet build (Join-Path $repoRoot 'DetectorIot.slnx') -c Debug
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$trayExe = Join-Path $repoRoot 'src\DetectorIot.Tray\bin\Debug\net9.0-windows\DetectorIot.Tray.exe'
if (Test-Path $trayExe) {
    Write-Host "Iniciando Tray Icon..." -ForegroundColor Green
    Start-Process -FilePath $trayExe
}

Write-Host "Iniciando DetectorIot.Service en http://127.0.0.1:5055 (Ctrl+C para detener)..." -ForegroundColor Green
dotnet run --project (Join-Path $repoRoot 'src\DetectorIot.Service\DetectorIot.Service.csproj') --no-build
