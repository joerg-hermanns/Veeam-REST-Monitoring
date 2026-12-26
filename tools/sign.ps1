<#
  Signs VeeamRestMonitor.exe with YOUR OWN code signing certificate, so that you can allow it in your virus scanner.

  .\sign.ps1                          uses the code signing certificate from the Windows certificate store
  .\sign.ps1 -Thumbprint 1A2B...      selects one if there are several
  .\sign.ps1 -PfxFile .\my.pfx        uses a PFX file (asks for the password)

  Smart cards and YubiKeys work as well: Windows asks for the PIN. If the certificate is not found, see
  docs\2-set-up-program.md, "Certificate on a YubiKey".

  No certificate yet? Request one from your company CA (template "Code Signing") or run new-signing-certificate.ps1.
  The signature is timestamped, so it stays valid after the certificate has expired. Only a hash is sent to the timestamp
  server. Without internet access, use -NoTimestamp.
#>
param(
    [string]$File,
    [string]$Thumbprint,
    [string]$PfxFile,
    [string]$TimestampServer = 'http://timestamp.digicert.com',
    [switch]$NoTimestamp   # a switch, because "powershell -File" loses an empty argument such as -TimestampServer ''
)
$ErrorActionPreference = 'Stop'
if ($NoTimestamp) { $TimestampServer = '' }
if (-not $File) {
    $File = '..\VeeamRestMonitor.exe', '..\dist\VeeamRestMonitor.exe' | ForEach-Object { Join-Path $PSScriptRoot $_ } | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $File) { throw 'VeeamRestMonitor.exe not found. Specify it with -File.' }
}
$File = (Resolve-Path -LiteralPath $File).ProviderPath

if ($PfxFile) {
    $path = (Resolve-Path -LiteralPath $PfxFile).ProviderPath
    $x509 = 'System.Security.Cryptography.X509Certificates.X509Certificate2'
    try { $cert = New-Object $x509 $path }   # works if the file has no password
    catch { $cert = New-Object $x509 ($path, (Read-Host 'Password of the PFX file' -AsSecureString)) }
} else {
    $found = @(Get-ChildItem Cert:\CurrentUser\My, Cert:\LocalMachine\My -CodeSigningCert |
        Where-Object { $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) -and $_.NotBefore -le (Get-Date) } |
        Sort-Object Thumbprint -Unique)
    if ($Thumbprint) {
        $wanted = $Thumbprint -replace '[^0-9A-Fa-f]', ''
        $found = @($found | Where-Object { $_.Thumbprint -eq $wanted })
    }
    if ($found.Count -eq 0) { throw 'No matching, valid code signing certificate with a private key found. Request one from your CA or run new-signing-certificate.ps1. If it is on a YubiKey or smart card: see "Certificate on a YubiKey" in docs\2-set-up-program.md.' }
    if ($found.Count -gt 1) {
        $found | Format-Table Thumbprint, Subject, Issuer, NotAfter -AutoSize | Out-String -Width 200 | Write-Host
        throw 'Several code signing certificates found. Select one with -Thumbprint.'
    }
    $cert = $found[0]
}

# With a smart card, every attempt asks for the PIN and a wrong one uses up a PIN try. Therefore never repeat automatically.
$onCard = -not $PfxFile -and [bool]((certutil.exe -user -silent -store My $cert.Thumbprint) -match 'Smart Card')
$maxTries = if ($onCard) { 1 } else { 3 }
if ($onCard) { Write-Host 'The key is on a smart card or YubiKey. Windows now asks for the PIN.' }

$options = @{ FilePath = $File; Certificate = $cert; HashAlgorithm = 'SHA256' }
if ($TimestampServer) { $options.TimestampServer = $TimestampServer }
for ($try = 1; ; $try++) {
    $sig = Set-AuthenticodeSignature @options -ErrorAction Continue
    if ($sig -and $sig.SignerCertificate -and ($sig.TimeStamperCertificate -or -not $TimestampServer)) { break }
    if ($try -ge $maxTries) {
        $reason = if ($sig) { $sig.StatusMessage }
        $now = Get-AuthenticodeSignature -LiteralPath $File
        if ($TimestampServer -and $now.SignerCertificate.Thumbprint -eq $cert.Thumbprint -and -not $now.TimeStamperCertificate) {
            throw "The file is signed, but WITHOUT a timestamp, so the signature expires with the certificate. $reason Is the timestamp server reachable? Run the script again, or use -NoTimestamp if this is intended."
        }
        throw "Signing failed: $reason Can the file be written, and is the certificate still valid?"
    }
    Start-Sleep -Seconds 3
}

$check = Get-AuthenticodeSignature -LiteralPath $File
if ($check.Status -notin 'Valid', 'UnknownError' -or $check.SignerCertificate.Thumbprint -ne $cert.Thumbprint) { throw "Unexpected signature state: $($check.Status) $($check.StatusMessage)" }
Write-Host "Signed:     $File"
Write-Host "Publisher:  $($cert.Subject)"
Write-Host "Thumbprint: $($cert.Thumbprint)"
if ($check.Status -eq 'Valid') { Write-Host 'Windows considers the signature valid.' }
else { Write-Host 'Windows does not trust your CA on this computer yet. Import the CA certificate into "Trusted Root Certification Authorities".' }
