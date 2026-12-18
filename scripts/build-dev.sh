#!/bin/bash
set -euo pipefail
mod_project_dir=$(cd "$(dirname "$0")/.." && pwd)
sdk_cmd=${MELVOR_DOTNET:-"$mod_project_dir/../.tools/dotnet/dotnet"}
if [ ! -x "$sdk_cmd" ]; then sdk_cmd=$(command -v dotnet || true); fi
[ -n "$sdk_cmd" ] || { echo 'Install the .NET 10 SDK or set MELVOR_DOTNET.' >&2; exit 1; }
melvor_app=${MELVOR_APP:-"$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2/Melvor2.app"}
game_data="$melvor_app/Contents/Resources/data_GamesByMalcs.Melvor2_macos_arm64"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
"$sdk_cmd" run --project "$mod_project_dir/Tests/Profiles.Tests.csproj"
"$sdk_cmd" build "$mod_project_dir/Loader/MelvorModLoader.csproj" -c Release "-p:GameData=$game_data"
