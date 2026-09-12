<#
.SYNOPSIS
    Builds an installer (Inno Setup) or, if Inno Setup is not installed, a
    portable ZIP.
.EXAMPLE
    .\scripts\make-installer.ps1
#>
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

& (Join-Path $PSScriptRoot 'publish.ps1') -Runtime $Runtime -Mode SelfContained

$published = "dist/$Runtime-selfcontained"
$iscc = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if ($iscc) {
    Write-Host "==> $iscc installer/Clipwell.iss" -ForegroundColor Cyan
    & $iscc "/DSourceDir=$((Resolve-Path $published).Path)" `
            "/DOutputDir=$((Resolve-Path 'dist').Path)" `
            "installer/Clipwell.iss"
    if ($LASTEXITCODE -ne 0) { throw "ISCC failed" }
    Write-Host "==> dist/Clipwell-Setup.exe" -ForegroundColor Green
} else {
    $zip = "dist/Clipwell-$Runtime-portable.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path "$published/*" -DestinationPath $zip
    Write-Host "==> Inno Setup not found, wrote the portable build instead: $zip" -ForegroundColor Yellow
    Write-Host "    Install Inno Setup 6 (https://jrsoftware.org/isdl.php) for a real installer."
}
