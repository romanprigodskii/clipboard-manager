<#
.SYNOPSIS
    Rebuilds Clipwell and (re)starts it. The Windows counterpart of the macOS
    scripts/run.sh.
.EXAMPLE
    .\scripts\run.ps1
    .\scripts\run.ps1 -Configuration Release
#>
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug'
)

$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

Get-Process Clipwell -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host "==> stopping the running instance (pid $($_.Id))"
    $_.CloseMainWindow() | Out-Null
    Start-Sleep -Milliseconds 200
    if (-not $_.HasExited) { $_ | Stop-Process -Force }
}

& (Join-Path $PSScriptRoot 'build.ps1') -Configuration $Configuration -NoTests

$exe = Join-Path (Get-Location) "src/Clipwell/bin/$Configuration/net8.0-windows/Clipwell.exe"
Start-Process $exe
Write-Host "==> Clipwell running. Icon in the notification area. Hot key: Ctrl+Shift+V" -ForegroundColor Green
