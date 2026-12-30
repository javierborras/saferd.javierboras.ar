param([Parameter(Mandatory)][ValidateSet('Reader','Admin')][string]$Role)
$ErrorActionPreference='Stop'
$cert=New-SelfSignedCertificate -Type Custom -Subject "CN=Deco-$Role-$env:COMPUTERNAME" -CertStoreLocation Cert:\CurrentUser\My -KeyAlgorithm RSA -KeyLength 3072 -KeyExportPolicy NonExportable -KeyUsage DigitalSignature -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.2') -NotAfter (Get-Date).AddYears(1)
$sha=[Security.Cryptography.SHA256]::Create()
try {
    $pin=[BitConverter]::ToString($sha.ComputeHash($cert.RawData)).Replace('-','')
    Write-Output "$($Role)Sha256=$pin"
} finally { $sha.Dispose() }
