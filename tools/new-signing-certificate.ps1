<#
  Creates a private CA and a code signing certificate for VeeamRestMonitor.exe. Run once.

  - The CA key exists only in memory and is discarded: nobody can issue further certificates under this CA.
  - The CA is restricted to code signing, so it cannot be abused for web sites or logins.
  - The signing key goes straight to GitHub as the encrypted secret SIGNING_PFX (requires a logged-in GitHub CLI "gh"),
    or, with -PfxFile, into an unprotected local file instead. Keep such a file secret.
  - The two public certificates are written to the folder "certificates". They are not secret.
#>
param(
    [string]$OutDir = (Join-Path $PSScriptRoot '..\certificates'),
    [string]$PfxFile,
    [int]$Years = 10,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
$OutDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
$caFile = Join-Path $OutDir 'VeeamRestMonitor-CA.cer'
$signFile = Join-Path $OutDir 'VeeamRestMonitor-Signing.cer'
if ((Test-Path $caFile) -and -not $Force) {
    throw "$caFile already exists. With -Force a NEW certificate is created; it must then be allowed again everywhere."
}
if (-not $PfxFile) {
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw 'GitHub CLI (gh) not found. Install it or use -PfxFile.' }
    Push-Location $PSScriptRoot
    try { $repo = gh repo view --json nameWithOwner --jq .nameWithOwner } finally { Pop-Location }
    if ($LASTEXITCODE -ne 0 -or -not $repo) { throw 'GitHub repository not found. Run "gh auth login" first.' }
}

$ns = 'System.Security.Cryptography'
$sha = [System.Security.Cryptography.HashAlgorithmName]::SHA256
$pad = [System.Security.Cryptography.RSASignaturePadding]::Pkcs1
function New-Request([string]$Name, $Key, [bool]$IsCa) {
    $r = New-Object "$ns.X509Certificates.CertificateRequest" ("CN=$Name", $Key, $sha, $pad)
    $usage = if ($IsCa) { 'KeyCertSign, CrlSign' } else { 'DigitalSignature' }
    $oids = New-Object "$ns.OidCollection"
    [void]$oids.Add((New-Object "$ns.Oid" '1.3.6.1.5.5.7.3.3'))   # code signing
    $r.CertificateExtensions.Add((New-Object "$ns.X509Certificates.X509BasicConstraintsExtension" ($IsCa, $IsCa, 0, $true)))
    $r.CertificateExtensions.Add((New-Object "$ns.X509Certificates.X509KeyUsageExtension" ([System.Security.Cryptography.X509Certificates.X509KeyUsageFlags]$usage, $true)))
    $r.CertificateExtensions.Add((New-Object "$ns.X509Certificates.X509EnhancedKeyUsageExtension" ($oids, $false)))
    $r.CertificateExtensions.Add((New-Object "$ns.X509Certificates.X509SubjectKeyIdentifierExtension" ($r.PublicKey, $false)))
    return $r
}

$from = [DateTimeOffset]::UtcNow.AddDays(-1)
$to = $from.AddYears($Years)
$caKey = New-Object "$ns.RSACng" 3072
$signKey = New-Object "$ns.RSACng" 3072
try {
    $ca = (New-Request 'VeeamRestMonitor Private CA' $caKey $true).CreateSelfSigned($from, $to)
    $serial = New-Object byte[] 16
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($serial); $rng.Dispose()
    $serial[0] = $serial[0] -band 0x7F
    # The signing certificate must not outlive the CA.
    $cert = (New-Request 'VeeamRestMonitor Code Signing' $signKey $false).Create($ca, $from, $ca.NotAfter, $serial)
    $withKey = [System.Security.Cryptography.X509Certificates.RSACertificateExtensions]::CopyWithPrivateKey($cert, $signKey)
    $pfx = $withKey.Export('Pfx')

    if ($PfxFile) {
        [IO.File]::WriteAllBytes($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PfxFile), $pfx)
    } else {
        [Convert]::ToBase64String($pfx) | gh secret set SIGNING_PFX --repo $repo
        if ($LASTEXITCODE -ne 0) { throw 'The secret could not be stored on GitHub. Nothing was changed.' }
    }
    [void](New-Item -ItemType Directory -Force $OutDir)
    [IO.File]::WriteAllBytes($caFile, $ca.Export('Cert'))
    [IO.File]::WriteAllBytes($signFile, $cert.Export('Cert'))
} finally {
    $caKey.Dispose(); $signKey.Dispose()
}
Write-Host "CA certificate:      $caFile"
Write-Host "  SHA-1 thumbprint:  $($ca.Thumbprint)"
Write-Host "Signing certificate: $signFile"
Write-Host "  SHA-1 thumbprint:  $($cert.Thumbprint)"
Write-Host "Valid until:         $($cert.NotAfter.ToString('yyyy-MM-dd'))"
Write-Host $(if ($PfxFile) { "Signing key:         $PfxFile (keep secret!)" } else { "Signing key:         stored as secret SIGNING_PFX in $repo" })
