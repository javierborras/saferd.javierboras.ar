$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet build SafeRD.slnx -c Release -v:q
if ($LASTEXITCODE) { throw 'Build' }
dotnet test SafeRD.slnx -c Release --no-build
if ($LASTEXITCODE) { throw 'Tests' }
& ./build-rdp.ps1 -SkipBuild
