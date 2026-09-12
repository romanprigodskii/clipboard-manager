#!/bin/bash
# Builds and tests the Windows app from macOS or Linux.
#
# The WPF project is compiled with EnableWindowsTargeting (set in
# Directory.Build.props), so everything — including XAML — can be verified on a
# machine that cannot run it. The unit tests cover the platform-neutral core
# (model, history store, search, retention, localisation) and do run here.
set -euo pipefail
cd "$(dirname "$0")/.."

if ! command -v dotnet >/dev/null; then
    echo "The .NET 8 SDK is required: https://dotnet.microsoft.com/download" >&2
    exit 1
fi

echo "==> dotnet build (win-x64, from $(uname -s))"
dotnet build Clipwell.sln -c Release --nologo

echo "==> dotnet test"
dotnet test tests/Clipwell.Core.Tests/Clipwell.Core.Tests.csproj -c Release --nologo

echo "==> OK. The executable itself can only be run on Windows."
