param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (!(Test-Path terminals/Source/Terminals/Terminals.csproj)) { & ./Restore-Terminals.ps1 }
function Invoke-BuildStep($exe, [string[]]$options) {
    & $exe @options
    if ($LASTEXITCODE) { throw "$exe failed ($LASTEXITCODE)" }
}
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$msbuild = & $vswhere -version "[17,18)" -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\MSBuild.exe' | Select-Object -First 1
if (!$msbuild) { throw 'Instalar MSBuild de Visual Studio' }
if (!$SkipBuild) { Invoke-BuildStep dotnet @('build','deco/DecoNet.slnx','-c','Release','-v:q') }
Push-Location deco
try { Invoke-BuildStep dotnet @('run','--no-build','-c','Release','--project','Deco.Check') }
finally { Pop-Location }
$refs = "$HOME/.nuget/packages/microsoft.netframework.referenceassemblies.net40/1.0.3/build/"
$flags = @("/p:SolutionDir=$PSScriptRoot\terminals\Source\","/p:RestoreRepositoryPath=$PSScriptRoot\terminals\Source\packages",'/nologo','/v:q','/p:Configuration=Debug','/p:RestorePackagesConfig=true')
if (Test-Path $refs) { $flags += "/p:TargetFrameworkRootPath=$refs" }
foreach ($project in 'Terminals','Terminals.Plugins.Rdp') {
    Invoke-BuildStep $msbuild (@("terminals/Source/$project/$project.csproj",'/restore') + $flags)
}

