[CmdletBinding()]
param(
    [Parameter(Mandatory)][uri]$Origin,
    [Parameter(Mandatory)][string]$ServerPfx,
    [Parameter(Mandatory)][string]$AdminSha256,
    [Parameter(Mandatory)][string]$ReaderSha256,
    [string]$BindAddress = "127.0.0.1",
    [int]$IntervalMinutes = 1440,
    [switch]$EnableRotation,
    [switch]$Simulation
)
$ErrorActionPreference = "Stop"
$exe = Join-Path $PSScriptRoot "../src/SafeRD.Host/bin/Release/net10.0-windows/SafeRD.Host.dll"
if (!(Test-Path -LiteralPath $exe)) { throw "Compilar primero con dotnet build -c Release" }
if (!$Origin.IsAbsoluteUri -or $Origin.Scheme -ne 'https' -or $Origin.PathAndQuery -ne '/') { throw 'Se requiere origen HTTPS sin ruta' }
$settings = @{
    PublicOrigin=$Origin.GetLeftPart([UriPartial]::Authority)
    ServerPfx=(Resolve-Path -LiteralPath $ServerPfx).Path
    AdminSha256=$AdminSha256
    ReaderSha256=$ReaderSha256
    BindAddress=$BindAddress
    IntervalMinutes=$IntervalMinutes
    EnableRotation=$EnableRotation.IsPresent
    RotationJournalPath=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../local/rotation.pending"))
    Simulation=$Simulation.IsPresent
    ASPNETCORE_ENVIRONMENT='Production'
    DOTNET_ENVIRONMENT='Production'
}
$secret=Read-Host 'Clave del PFX del servidor' -AsSecureString
$settings.ServerPassword=[Net.NetworkCredential]::new('pfx',$secret).Password
if (!$Simulation) {
    $settings.DecoSha256=(Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../local/deco.pin')).Trim()
    $settings.DecoEmail=Read-Host 'Correo TP-Link ID'
    $secret=Read-Host 'Clave del propietario' -AsSecureString
    $settings.DecoPassword=[Net.NetworkCredential]::new('deco',$secret).Password
}
$previous=@{}
Push-Location $PSScriptRoot
try {
    foreach ($k in $settings.Keys) {
        $previous[$k]=[Environment]::GetEnvironmentVariable($k,'Process')
        [Environment]::SetEnvironmentVariable($k,[string]$settings[$k],'Process')
    }
    & dotnet $exe --nat-only
} finally {
    Pop-Location
    foreach ($k in $previous.Keys) { [Environment]::SetEnvironmentVariable($k,$previous[$k],'Process') }
    $settings.Clear()
    $secret.Dispose()
}
