#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
./bootstrap.sh
game=${SP2_GAME:-"$HOME/.local/share/Steam/steamapps/common/SimplePlanes 2"}
managed="$game/SimplePlanes 2_Data/Managed"
if [[ ! -f "$managed/Game.dll" ]]; then
  echo "Set SP2_GAME to the SimplePlanes 2 directory." >&2
  exit 1
fi
sdk=$(dotnet --list-sdks | tail -1 |awk '{gsub(/[][]/,"",$2);print $2"/"$1}')
refs=()
for lib in mscorlib System System.Core System.Xml System.Xml.Linq netstandard Game Jundroo.Packages Newtonsoft.Json UnityEngine UnityEngine.{CoreModule,TerrainModule,PhysicsModule,ImageConversionModule,UI,AudioModule,InputLegacyModule} FishNet.Runtime;do
  refs+=("-r:$managed/$lib.dll")
done
out=.local/SimplePlanesRpc
mkdir -p "$out"
cp .local/{KRPC.Core.dll,KRPC.Core.xml,Google.Protobuf.dll} "$out/"
dotnet "$sdk/Roslyn/bincore/csc.dll" -nologo -nostdlib -target:library -optimize+ "${refs[@]}" -r:.local/KRPC.Core.dll -r:.local/Google.Protobuf.dll -out:"$out/SimplePlanesRpc.dll" -doc:"$out/SimplePlanesRpc.xml" -nowarn:1591 src/*.cs unity/*.cs
dotnet "$sdk/Roslyn/bincore/csc.dll" -nologo -nostdlib -target:library -optimize+ "${refs[@]}" -out:"$out/Sp2RpcEntry.dll" native/Entry.cs
# Read the mod format identifiers from the local game at build time.
"${ILSPYCMD:-ilspycmd}" --disable-updatecheck -t Assets.Scripts.Mods.AssetHeaders "$managed/Game.dll" |
  python3 -m native.bundle "$out/Sp2RpcEntry.dll" "$out/sp2rpc.sp2-mod"
