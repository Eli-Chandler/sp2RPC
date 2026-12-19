#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
./bootstrap.sh
dotnet publish SimplePlanesRpc.csproj -c Release -o .local/publish
