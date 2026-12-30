$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet build SafeRD.slnx -c Release -v:q
if ($LASTEXITCODE) { throw 'Build' }
dotnet test SafeRD.slnx -c Release --no-build
if ($LASTEXITCODE) { throw 'Tests' }
& ./build-rdp.ps1 -SkipBuild
python tools/smoke.py src/SafeRD.Host/bin/Release/net10.0-windows/SafeRD.Host.dll
if ($LASTEXITCODE) { throw 'Smoke' }
powershell.exe -NoProfile -File tools/check-plugin.ps1
if ($LASTEXITCODE) { throw 'RDP' }
