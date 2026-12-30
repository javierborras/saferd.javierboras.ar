#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [string]$InstallDir = 'C:\Program Files\PortWatch'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
& (Join-Path $PSScriptRoot 'build-installer.ps1')
$setup = Join-Path $root 'artifacts\setup\PortWatch.Setup.exe'
& $setup --install-dir $InstallDir
exit $LASTEXITCODE
