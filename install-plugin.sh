#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
game=${SP2_GAME:-"$HOME/.local/share/Steam/steamapps/common/SimplePlanes 2"}
if [[ ! -f "$game/BepInEx/core/BepInEx.dll" || ! -f "$game/SimplePlanes 2_Data/Managed/Game.dll" ]]; then
  echo "Set SP2_GAME to the SimplePlanes 2 directory with BepInEx 5 installed." >&2
  exit 1
fi
if [[ -f SimplePlanesRpc.dll ]]; then
  ./bootstrap.sh
  source_dir=.
else
  ./build-plugin.sh
  source_dir=.local/SimplePlanesRpc
fi
install -Dm644 -t "$game/BepInEx/plugins/SimplePlanesRpc" \
  "$source_dir"/SimplePlanesRpc.{dll,xml} .local/{KRPC.Core.dll,KRPC.Core.xml,Google.Protobuf.dll}
echo "Installed sp2RPC. Follow README.md to enable the listener and install the Python client."
