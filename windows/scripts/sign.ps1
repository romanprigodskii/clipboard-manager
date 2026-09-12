<#
.SYNOPSIS
    Signs Clipwell.exe and the installer with a code-signing certificate.
.DESCRIPTION
    The Windows counterpart of the macOS scripts/notarize.sh: signing is what
    removes the SmartScreen "Windows protected your PC" warning for everyone
    else. Reputation still builds up over the first downloads, but a signed
    binary from a known publisher clears the warning much faster (immediately
    with an EV certificate).

    Needs signtool.exe from the Windows SDK and either a .pfx file or a
    certificate installed in the current user's store.
.EXAMPLE
    .\scripts\sign.ps1 -Pfx .\cert.pfx -Password (Read-Host -AsSecureString)
    .\scripts\sign.ps1 -Thumbprint 1A2B3C...
#>
param(
    [string]$Pfx,
    [System.Security.SecureString]$Password,
    [string]$Thumbprint,
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    [string[]]$Files
)

$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

if (-not $Pfx -and -not $Thumbprint) {
    throw "Pass -Pfx <file> (with -Password) or -Thumbprint <cert thumbprint>."
}

$signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '\\x64\\' } |
    Sort-Object FullName -Descending | Select-Object -First 1
if (-not $signtool) { throw "signtool.exe not found — install the Windows SDK." }

if (-not $Files) {
    $Files = @(
        'dist/win-x64-selfcontained/Clipwell.exe',
        'dist/Clipwell-Setup.exe'
    ) | Where-Object { Test-Path $_ }
}
if (-not $Files) { throw "Nothing to sign — run scripts/publish.ps1 first." }

# Timestamping is what keeps the signature valid after the certificate expires.
$args = @('sign', '/fd', 'SHA256', '/td', 'SHA256', '/tr', $TimestampUrl, '/v')
if ($Pfx) {
    $plain = [Runtime.InteropServices.Marshal]::PtrToStringAuto(
        [Runtime.InteropServices.Marshal]::SecureStringToBSTR($Password))
    $args += @('/f', (Resolve-Path $Pfx).Path, '/p', $plain)
} else {
    $args += @('/sha1', $Thumbprint)
}

foreach ($file in $Files) {
    Write-Host "==> signing $file" -ForegroundColor Cyan
    & $signtool.FullName @args (Resolve-Path $file).Path
    if ($LASTEXITCODE -ne 0) { throw "signtool failed for $file" }
}

Write-Host "==> signed $($Files.Count) file(s)." -ForegroundColor Green
