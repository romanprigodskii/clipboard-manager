<#
.SYNOPSIS
    Builds Clipwell (Debug by default) and runs the unit tests.
.EXAMPLE
    .\scripts\build.ps1
    .\scripts\build.ps1 -Configuration Release -NoTests
#>
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [switch]$NoTests
)

$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

Write-Host "==> dotnet build ($Configuration)" -ForegroundColor Cyan
dotnet build Clipwell.sln -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { throw "build failed" }

if (-not $NoTests) {
    Write-Host "==> dotnet test" -ForegroundColor Cyan
    dotnet test tests/Clipwell.Core.Tests/Clipwell.Core.Tests.csproj -c $Configuration --nologo
    if ($LASTEXITCODE -ne 0) { throw "tests failed" }
}

$exe = Join-Path (Get-Location) "src/Clipwell/bin/$Configuration/net8.0-windows/Clipwell.exe"
Write-Host "==> Built $exe" -ForegroundColor Green
