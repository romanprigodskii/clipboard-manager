<#
.SYNOPSIS
    Produces a shippable build in dist/.
.DESCRIPTION
    SelfContained (default) bundles the .NET runtime into one Clipwell.exe, so
    it runs on a clean Windows 10/11 with nothing installed. Framework needs the
    .NET Desktop Runtime 8 on the machine but is ~60 MB smaller.
.EXAMPLE
    .\scripts\publish.ps1
    .\scripts\publish.ps1 -Runtime win-arm64
    .\scripts\publish.ps1 -Mode Framework
#>
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64',
    [ValidateSet('SelfContained', 'Framework')]
    [string]$Mode = 'SelfContained'
)

$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

$out = "dist/$Runtime-$($Mode.ToLower())"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }

$common = @(
    'publish', 'src/Clipwell/Clipwell.csproj',
    '-c', 'Release',
    '-r', $Runtime,
    '-o', $out,
    '--nologo',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:DebugType=embedded',
    # WPF does not support trimming; stating it keeps the SDK from warning.
    '-p:PublishTrimmed=false'
)

if ($Mode -eq 'SelfContained') {
    $common += @('--self-contained', 'true', '-p:EnableCompressionInSingleFile=true')
} else {
    $common += @('--self-contained', 'false')
}

Write-Host "==> dotnet $($common -join ' ')" -ForegroundColor Cyan
dotnet @common
if ($LASTEXITCODE -ne 0) { throw "publish failed" }

$exe = Join-Path (Get-Location) "$out/Clipwell.exe"
$size = [math]::Round((Get-Item $exe).Length / 1MB, 1)
Write-Host "==> $exe ($size MB)" -ForegroundColor Green
Write-Host "    Unsigned builds get a SmartScreen warning on first run:" -ForegroundColor Yellow
Write-Host "    More info -> Run anyway. Signing with a code-signing certificate removes it."
