#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
tag=$(git describe --exact-match --tags --match 'v[0-9]*' HEAD)
git diff --quiet HEAD -- || { echo "Commit changes before packaging" >&2; exit 1; }
./build-plugin.sh
mkdir -p dist
archive=sp2RPC-$tag-plugin.zip
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
uv build --wheel --out-dir "$tmp" python
zip -jq "$tmp/$archive" .local/SimplePlanesRpc/SimplePlanesRpc.{dll,xml} \
  .local/SimplePlanesRpc/sp2rpc.sp2-mod install.py SHA256SUMS install-plugin.sh LICENSE README.md examples/telemetry.py "$tmp"/sp2rpc-*.whl
mv "$tmp/$archive" dist/
(cd dist && sha256sum "$archive" > "$archive.sha256")
