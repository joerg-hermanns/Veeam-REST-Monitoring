# Tests the signing scripts. Installs a temporary CA machine-wide, therefore only meant for throwaway machines (CI).
$ErrorActionPreference = 'Stop'
if (-not $env:CI) { throw 'This test changes the certificate stores and therefore only runs in CI.' }
$tools = Join-Path $PSScriptRoot '..\tools'
$dir = Join-Path $env:RUNNER_TEMP 'signing'; [void](New-Item -ItemType Directory -Force $dir)
$exe = Join-Path $dir 'VeeamRestMonitor.exe'
Copy-Item (Join-Path $PSScriptRoot '..\dist\VeeamRestMonitor.exe*') $dir
function Assert-That([bool]$Ok, [string]$What) { if (-not $Ok) { throw "FAILED: $What" }; Write-Host "ok: $What" }
function Get-Failure([scriptblock]$Block) { try { & $Block | Out-Null; '' } catch { "$_" } }

Assert-That ((Get-Failure { & "$tools\sign.ps1" -File $exe }) -like '*No matching*') 'clear message without a certificate'
& "$tools\new-signing-certificate.ps1" -Name 'CI Test' -OutDir "$dir\certificates"
Assert-That ((Get-Failure { & "$tools\new-signing-certificate.ps1" -OutDir "$dir\certificates" }) -like '*already exists*') 'existing certificate is not replaced'
$thumb = (New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 "$dir\certificates\Signing.cer").Thumbprint
$stored = Get-Item "Cert:\CurrentUser\My\$thumb"
Assert-That ((Get-Failure { $stored.Export('Pfx', 'x') }) -ne '') 'key cannot be exported'

& "$tools\sign.ps1" -File $exe
Assert-That ((Get-AuthenticodeSignature $exe).Status -eq 'UnknownError') 'signed, CA not trusted yet'
Import-Certificate "$dir\certificates\CA.cer" -CertStoreLocation Cert:\LocalMachine\Root | Out-Null
$s = Get-AuthenticodeSignature $exe
Assert-That ($s.Status -eq 'Valid' -and $s.SignerCertificate.Thumbprint -eq $thumb -and $s.TimeStamperCertificate) 'valid and timestamped once the CA is trusted'
Assert-That ((& $exe version) -match '^\d') 'signed program runs'

$other = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=Other' -CertStoreLocation Cert:\CurrentUser\My
Assert-That ((Get-Failure { & "$tools\sign.ps1" -File $exe }) -like '*Several*') 'asks to choose between several certificates'
# Same call as in the documentation: "powershell -File" treats arguments differently from a call within PowerShell.
powershell -NoProfile -ExecutionPolicy Bypass -File "$tools\sign.ps1" -File $exe -Thumbprint $thumb.ToLower() -NoTimestamp
Assert-That ($LASTEXITCODE -eq 0) 'documented call with powershell -File'
$s = Get-AuthenticodeSignature $exe
Assert-That ($s.Status -eq 'Valid' -and -not $s.TimeStamperCertificate) 'selection by thumbprint, without timestamp'

$pfx = "$dir\other.pfx"
[IO.File]::WriteAllBytes($pfx, $other.Export('Pfx'))
& "$tools\sign.ps1" -File $exe -PfxFile $pfx -TimestampServer ''
Assert-That ((Get-AuthenticodeSignature $exe).SignerCertificate.Thumbprint -eq $other.Thumbprint) 'signing with a PFX file'

$b = [IO.File]::ReadAllBytes($exe); $b[2000] = $b[2000] -bxor 1; [IO.File]::WriteAllBytes($exe, $b)
Assert-That ((Get-AuthenticodeSignature $exe).Status -eq 'HashMismatch') 'modification is detected'
