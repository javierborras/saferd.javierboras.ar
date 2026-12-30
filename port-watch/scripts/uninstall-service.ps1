#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [string]$InstallDir = 'C:\Program Files\PortWatch'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$localSetup = Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\setup\PortWatch.Setup.exe'
$exe = $localSetup

if (-not (Test-Path $exe)) {
    throw "No se encontró PortWatch.Setup.exe. Compilá el instalador primero."
}

& $exe --uninstall --install-dir $InstallDir
exit $LASTEXITCODE
