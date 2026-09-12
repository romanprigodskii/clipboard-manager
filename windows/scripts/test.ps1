<#
.SYNOPSIS
    Runs the unit tests for the platform-neutral core (model, history store,
    search, retention, localisation).
#>
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
dotnet test tests/Clipwell.Core.Tests/Clipwell.Core.Tests.csproj --nologo
