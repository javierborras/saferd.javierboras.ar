$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    foreach ($project in 'src/SafeRD.Domain','src/SafeRD.Application','src/SafeRD.Infrastructure/Deco.Tmp') {
        dotnet pack $project -c Release -o artifacts/packages
        if ($LASTEXITCODE) { throw $project }
    }
} finally { Pop-Location }
