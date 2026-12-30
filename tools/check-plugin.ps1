# Run under Windows PowerShell (CLR 4).
$ErrorActionPreference = 'Stop'
$dir = Join-Path $PSScriptRoot '..\clients\terminals\Build\Output\Debug'
foreach ($dll in 'Terminals.Common','log4net','Newtonsoft.Json','ICSharpCode.SharpZipLib','Plugins\Rdp\MSTSCLib','Plugins\Rdp\AxInterop.MSTSCLib','Plugins\Rdp\Terminals.Plugins.Rdp') {
    $assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path "$dir\$dll.dll").Path)
}
$types = $assembly.GetTypes()
if ('RDPConnection' -notin $types.Name) { throw 'RDPConnection' }
Write-Output "RDP assembly loaded ($($types.Count) types)"
