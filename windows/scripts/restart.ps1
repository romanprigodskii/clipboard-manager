<#
.SYNOPSIS
    Restarts the same build without recompiling — handy when you want the app
    back exactly as it was.
#>
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug'
)

$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

$exe = Join-Path (Get-Location) "src/Clipwell/bin/$Configuration/net8.0-windows/Clipwell.exe"
if (-not (Test-Path $exe)) { throw "$exe not found — run scripts/build.ps1 first" }

# --quit asks the running instance to flush its history and exit cleanly,
# instead of killing it mid-write.
Start-Process $exe -ArgumentList '--quit' -Wait
Start-Sleep -Milliseconds 400
Get-Process Clipwell -ErrorAction SilentlyContinue | Stop-Process -Force

Start-Process $exe
Write-Host "==> Clipwell restarted (same build)." -ForegroundColor Green
