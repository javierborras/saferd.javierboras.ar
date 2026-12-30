[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$androidRoot = Join-Path $repoRoot "clients\DetectorIot.Android"
$publishDir = Join-Path $repoRoot "publish\android"
$outputApk = Join-Path $publishDir "DetectorIot.apk"

# Locate OpenJDK 17
$jdkCandidates = @(
    "C:\Program Files (x86)\Android\openjdk\jdk-17.0.14",
    "C:\Program Files\Android\openjdk\jdk-17.0.14"
)
$jdkHome = $jdkCandidates | Where-Object { Test-Path (Join-Path $_ "bin\java.exe") } | Select-Object -First 1
if (-not $jdkHome) {
    throw "No se encontro OpenJDK 17 en las rutas esperadas."
}

$sdkHome = "C:\Program Files (x86)\Android\android-sdk"
if (-not (Test-Path $sdkHome)) {
    throw "No se encontro Android SDK en $sdkHome"
}

$env:JAVA_HOME = $jdkHome
$env:ANDROID_HOME = $sdkHome
$env:ANDROID_SDK_ROOT = $sdkHome
$env:PATH = "$jdkHome\bin;$env:PATH"

# Ensure local.properties
$escapedSdk = $sdkHome.Replace("\", "\\").Replace(":", "\:")
Set-Content -Path (Join-Path $androidRoot "local.properties") -Value "sdk.dir=$escapedSdk" -Encoding ASCII

# Ensure local release keystore (gitignored)
$keystoreDir = Join-Path $androidRoot "keystore"
$keystoreFile = Join-Path $keystoreDir "detector-iot-release.jks"
$keystoreProps = Join-Path $keystoreDir "keystore.properties"

if (-not (Test-Path $keystoreFile) -or -not (Test-Path $keystoreProps)) {
    New-Item -ItemType Directory -Path $keystoreDir -Force | Out-Null
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $bytes = New-Object byte[] 24
    $rng.GetBytes($bytes)
    $storePass = [Convert]::ToBase64String($bytes).Replace("/", "A").Replace("+", "B").Replace("=", "C")
    $keytool = Join-Path $jdkHome "bin\keytool.exe"

    Write-Host "Generando keystore local de firma release..." -ForegroundColor Cyan
    & $keytool -genkeypair -v `
        -keystore $keystoreFile `
        -alias "detectoriot" `
        -keyalg RSA `
        -keysize 2048 `
        -validity 10000 `
        -storepass $storePass `
        -keypass $storePass `
        -dname "CN=DetectorIoT, O=Personal, L=Buenos Aires, C=AR" | Out-Null

    @(
        "storeFile=keystore/detector-iot-release.jks"
        "storePassword=$storePass"
        "keyAlias=detectoriot"
        "keyPassword=$storePass"
    ) | Set-Content -Path $keystoreProps -Encoding ASCII
}

Write-Host "Ejecutando tests unitarios y compilando APK release..." -ForegroundColor Cyan
Push-Location $androidRoot
try {
    & ".\gradlew.bat" testDebugUnitTest assembleRelease --no-daemon
    if ($LASTEXITCODE -ne 0) {
        throw "Gradle fallo con codigo $LASTEXITCODE"
    }
}
finally {
    Pop-Location
}

$builtApk = Join-Path $androidRoot "app\build\outputs\apk\release\app-release.apk"
if (-not (Test-Path $builtApk)) {
    throw "No se encontro el APK generado en $builtApk"
}

New-Item -ItemType Directory -Path $publishDir -Force | Out-Null
Copy-Item -Path $builtApk -Destination $outputApk -Force

$apksigner = Join-Path $sdkHome "build-tools\35.0.0\apksigner.bat"
if (Test-Path $apksigner) {
    Write-Host "Verificando firma con apksigner..." -ForegroundColor Cyan
    & $apksigner verify --print-certs $outputApk
    if ($LASTEXITCODE -ne 0) {
        throw "apksigner verify fallo con codigo $LASTEXITCODE"
    }
}

$info = Get-Item $outputApk
$sizeMb = [Math]::Round($info.Length / 1MB, 2)
Write-Host ""
Write-Host "APK listo: $outputApk ($sizeMb MB)" -ForegroundColor Green
