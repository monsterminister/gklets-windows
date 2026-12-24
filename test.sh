#!/bin/zsh
# Runs the tests for everything that does not need Windows.
cd "${0:A:h}"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
"$(command -v dotnet || echo ~/.dotnet/dotnet)" run --project tests/Tests.csproj
