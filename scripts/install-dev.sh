#!/bin/bash
set -euo pipefail
mod_project_dir=$(cd "$(dirname "$0")/.." && pwd)
melvor_app=${MELVOR_APP:-"$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2/Melvor2.app"}
loader_dll="$mod_project_dir/Loader/bin/Release/net10.0/osx-arm64/MelvorModLoader.dll"
[ -f "$loader_dll" ] || { echo 'Run bash scripts/build-dev.sh first.' >&2; exit 1; }
[ -f "$melvor_app/Contents/Info.plist" ] || { echo "Game app not found: $melvor_app" >&2; exit 1; }
if pgrep -f "$melvor_app/Contents/MacOS/Melvor2" >/dev/null; then
    echo 'Save and quit Melvor before installing. No files were changed.' >&2
    exit 1
fi
snapshot="$mod_project_dir/../loader-dev-backups/$(date +%Y-%m-%d_%H-%M-%S)-$$"
mkdir -p "$snapshot"
ditto "$melvor_app" "$snapshot/Melvor2.app"
game_saves="$HOME/Library/Application Support/Games By Malcs/Melvor Idle 2"
if [ -d "$game_saves" ]; then ditto "$game_saves" "$snapshot/save-data"; fi
loader_data="$HOME/Library/Application Support/MelvorModLoader"
if [ -d "$loader_data" ]; then ditto "$loader_data" "$snapshot/loader-data"; fi
for suffix in arm64 x86_64; do
    destination="$melvor_app/Contents/Resources/data_MelvorModLoader_macos_$suffix/MelvorModLoader.dll"
    if [ -f "$destination" ]; then cp "$loader_dll" "$destination"; fi
done
codesign --force --deep --sign - "$melvor_app"
echo "Development loader installed. Rollback snapshot: $snapshot"
echo 'Launch through Steam. Normal launches start with No Mods.'
