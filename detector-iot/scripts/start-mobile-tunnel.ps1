<#
.SYNOPSIS
    Abre un tunel HTTPS seguro con Cloudflare (cloudflared) hacia DetectorIot.Service (127.0.0.1:5055)
    y muestra el enlace directo con token para abrir e instalar la App PWA en tu celular Android.
#>
[CmdletBinding()]
param(
    [string]$LocalUrl = 'http://127.0.0.1:5055'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$cloudflared = Get-Command cloudflared -ErrorAction SilentlyContinue
if (-not $cloudflared) {
    Write-Error "No se encontro cloudflared en PATH. Instalalo con: winget install Cloudflare.cloudflared"
}

try {
    $pairing = Invoke-RestMethod -Uri "$LocalUrl/api/mobile/pairing" -Method Get -TimeoutSec 5
} catch {
    Write-Error "DetectorIot.Service no responde en $LocalUrl. Inicialo primero con .\scripts\run-dev.ps1 o .\scripts\install-service.ps1."
}

$token = $pairing.apiToken
Write-Host "=== Iniciando Cloudflare Tunnel HTTPS para App Celular ===" -ForegroundColor Cyan
Write-Host "Token de acceso remoto : $token" -ForegroundColor Yellow
Write-Host "Esperando URL HTTPS de Cloudflare..." -ForegroundColor DarkGray

$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $cloudflared.Source
$psi.Arguments = "tunnel --url $LocalUrl --no-autoupdate"
$psi.RedirectStandardError = $true
$psi.RedirectStandardOutput = $true
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $false

$proc = New-Object System.Diagnostics.Process
$proc.StartInfo = $psi
$null = $proc.Start()

$printedLink = $false
try {
    while (-not $proc.HasExited) {
        $line = $proc.StandardError.ReadLine()
        if ($null -eq $line) { break }
        if (-not $printedLink -and $line -match '(https://[a-z0-9-]+\.trycloudflare\.com)') {
            $tunnelUrl = $Matches[1]
            $mobileLink = "$tunnelUrl/mobile.html#token=$token"
            $printedLink = $true
            Write-Host ""
            Write-Host "=====================================================================" -ForegroundColor Green
            Write-Host " ABRE ESTE ENLACE EN CHROME DE TU ANDROID:" -ForegroundColor Green
            Write-Host " $mobileLink" -ForegroundColor White
            Write-Host "=====================================================================" -ForegroundColor Green
            Write-Host "1. Abri ese link en tu celular (te loguea automaticamente con el token)." -ForegroundColor Cyan
            Write-Host "2. Toca 'Activar Push' y acepta el permiso de notificaciones." -ForegroundColor Cyan
            Write-Host "3. Menu Chrome (3 puntos) -> 'Instalar aplicacion' o 'Agregar a pantalla principal'." -ForegroundColor Cyan
            Write-Host "Nota: deja esta ventana abierta (o usa un Named Tunnel permanente en Cloudflare)." -ForegroundColor DarkGray
            Write-Host ""
        }
    }
} finally {
    if (-not $proc.HasExited) { $proc.Kill() }
}
