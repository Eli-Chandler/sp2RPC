#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
game=${SP2_GAME:-"$HOME/.local/share/Steam/steamapps/common/SimplePlanes 2"}
if [[ ! -f "$game/SimplePlanes 2_Data/Managed/Game.dll" ]]; then
  echo "Set SP2_GAME to the SimplePlanes 2 directory." >&2
  exit 1
fi
if [[ ! -e "$game/winhttp.dll" && ! -e "$game/doorstop_config.ini" && ! -e "$game/BepInEx" ]]; then
  mkdir -p .local
  archive=.local/BepInEx.zip
  if [[ ! -f $archive ]]; then
    curl --retry 3 -fLsS https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip -o "$archive.tmp"
    mv "$archive.tmp" "$archive"
  fi
  echo "6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755  $archive" | sha256sum -c -
  unzip -nq "$archive" 'BepInEx/*' winhttp.dll doorstop_config.ini -d "$game"
fi
for file in winhttp.dll doorstop_config.ini BepInEx/core/{BepInEx,0Harmony}.dll; do
  if [[ ! -f "$game/$file" ]]; then
    echo "Existing loader setup is missing $file. Check BepInEx 5 x64 before continuing." >&2
    exit 1
  fi
done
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
