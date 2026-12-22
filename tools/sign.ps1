<#
  Signs a file with the key from the environment variable SIGNING_PFX (Base64) or from -PfxFile, and checks the result.
  The signature is timestamped, so it stays valid after the certificate has expired.
#>
param(
    [Parameter(Mandatory = $true)][string]$File,
    [string]$PfxFile,
    [string]$CertDir = (Join-Path $PSScriptRoot '..\certificates'),
    [string]$TimestampServer = 'http://timestamp.digicert.com'
)
$ErrorActionPreference = 'Stop'
[byte[]]$bytes = if ($PfxFile) { [IO.File]::ReadAllBytes((Resolve-Path $PfxFile).ProviderPath) }
         else { [Convert]::FromBase64String(($env:SIGNING_PFX -replace '[^A-Za-z0-9+/=]', '')) }
if ($bytes.Length -eq 0) { throw 'No signing key: set SIGNING_PFX or use -PfxFile.' }
$x509 = 'System.Security.Cryptography.X509Certificates.X509Certificate2'
$cert = New-Object $x509 (, $bytes)
$expected = New-Object $x509 ((Resolve-Path (Join-Path $CertDir 'VeeamRestMonitor-Signing.cer')).ProviderPath)
if ($cert.Thumbprint -ne $expected.Thumbprint) { throw "The signing key does not belong to the certificate in $CertDir." }

for ($try = 1; ; $try++) {
    $sig = Set-AuthenticodeSignature -FilePath $File -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $TimestampServer -ErrorAction Continue
    if ($sig -and $sig.TimeStamperCertificate) { break }
    if ($try -ge 3) { throw 'Signing failed, or the timestamp server did not answer.' }
    Start-Sleep -Seconds 5
}
# The private CA is not trusted on the build machine, so "UnknownError" (untrusted root) is expected here. "HashMismatch" and "NotSigned" are not.
$check = Get-AuthenticodeSignature $File
if ($check.Status -notin 'Valid', 'UnknownError' -or $check.SignerCertificate.Thumbprint -ne $expected.Thumbprint) { throw "Unexpected signature state: $($check.Status)" }
Write-Host "Signed: $File ($($check.SignerCertificate.Subject), timestamp by $($check.TimeStamperCertificate.Subject))"
