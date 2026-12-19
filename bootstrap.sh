#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p .local
cd .local
while read -r hash file; do
  if [[ ! -e $file ]]; then
    if [[ -f ${KRPC_CACHE:-/nonexistent}/$file ]]; then
      cp "$KRPC_CACHE/$file" "$file"
    else
      curl --retry 3 -fsSL "https://github.com/krpc/krpc/releases/download/v0.8.0/$file" -o "$file.tmp"
      echo "$hash  $file.tmp" | sha256sum -c -
      mv "$file.tmp" "$file"
    fi
  fi
  echo "$hash  $file" | sha256sum -c -
done < ../SHA256SUMS
unzip -joq krpc-0.8.0.zip 'GameData/kRPC/KRPC.Core.dll' 'GameData/kRPC/Google.Protobuf.dll' 'GameData/kRPC/KRPC.Core.xml'
