<#
.SYNOPSIS
  Baut VeeamRestMonitor.exe mit dem in Windows enthaltenen C#-Compiler (.NET Framework 4.x). Es muss nichts installiert werden.
#>
param([string]$OutDir = (Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw '.NET Framework 4.x wurde nicht gefunden.' }
New-Item -ItemType Directory -Force $OutDir | Out-Null
$exe = Join-Path $OutDir 'VeeamRestMonitor.exe'
& $csc /nologo /target:exe /platform:anycpu /optimize+ /warnaserror+ /codepage:65001 "/out:$exe" "/win32manifest:$PSScriptRoot\src\app.manifest" `
    /r:System.Core.dll /r:System.Xml.dll /r:System.Security.dll /r:System.Web.Extensions.dll "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build fehlgeschlagen.' }
Copy-Item "$PSScriptRoot\src\App.config" "$exe.config" -Force
Write-Host "Erstellt: $exe"
