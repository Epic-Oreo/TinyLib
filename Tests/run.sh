#!/bin/sh
# Runs TinyLib's self-test with mono against bin/Debug/TinyLib.dll (build TinyLib first).
# GAME_DIR defaults to the CrossOver install, like TinyT.Shared.props.
set -e
here="$(cd "$(dirname "$0")" && pwd)"
lib="$here/.."
game="${GAME_DIR:-$HOME/Library/Application Support/CrossOver/Bottles/Steam/drive_c/Program Files (x86)/Steam/steamapps/common/Tiny Terraces/TinyTerraces}"
managed="$game/Tiny Terraces_Data/Managed"
melon="$game/MelonLoader/net472"
out="$lib/obj/SelfTest"
mkdir -p "$out"

# Copy only what the test loads: putting the game's Managed folder on MONO_PATH would load its mscorlib.
cp "$lib/bin/Debug/TinyLib.dll" "$managed/Assembly-CSharp.dll" "$managed"/MessagePack*.dll "$managed/UnityEngine.CoreModule.dll" "$managed/UnityEngine.SharedInternalsModule.dll" "$melon/MelonLoader.dll" "$melon/0Harmony.dll" "$out/"
mcs -nologo -out:"$out/SelfTest.exe" -r:"$out/TinyLib.dll" -r:"$out/UnityEngine.CoreModule.dll" -r:"$out/Assembly-CSharp.dll" "$here/SelfTest.cs"
mono "$out/SelfTest.exe" "$here"
