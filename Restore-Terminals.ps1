# Restore the original sources without overwriting the SafeRD overlay.
$ErrorActionPreference = 'Stop'
$revision = '7c4b2bae749cb9e3f5474f3f10e46ec5214fc726'
$cache = Join-Path $PSScriptRoot "local/terminals-$revision"
$target = Join-Path $PSScriptRoot 'clients/terminals'
if (!(Test-Path "$cache/.git")) {
    git clone --no-checkout https://github.com/Terminals-Origin/Terminals.git $cache
    if ($LASTEXITCODE) { throw 'No se pudo descargar Terminals' }
}
git -C $cache checkout --detach $revision
if ($LASTEXITCODE -or (git -C $cache rev-parse HEAD) -ne $revision) { throw 'Revision incorrecta' }
robocopy $cache $target /E /XC /XN /XO /XD .git /R:1 /W:1 /NFL /NDL /NJH /NJS
if ($LASTEXITCODE -ge 8) { throw 'No se pudo restaurar Terminals' }
$global:LASTEXITCODE = 0
