#!/bin/zsh
# Builds self-contained test versions into dist/. Usage: ./build.sh [win-arm64] [win-x64]
set -e
cd "${0:A:h}"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet=$(command -v dotnet || echo ~/.dotnet/dotnet)
targets=("$@"); (( $# )) || targets=(win-x64 win-arm64)
for rid in $targets; do
  "$dotnet" publish src/Gklets.csproj -c Release -r $rid --self-contained -o dist/$rid
done
