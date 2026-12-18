#!/bin/bash
set -euo pipefail
snapshot=${1:?Pass the rollback snapshot folder containing Melvor2.app}
melvor_app=${MELVOR_APP:-"$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2/Melvor2.app"}
[ -f "$snapshot/Melvor2.app/Contents/Info.plist" ] || { echo 'Snapshot does not contain a game app.' >&2; exit 1; }
if pgrep -f "$melvor_app/Contents/MacOS/Melvor2" >/dev/null; then
    echo 'Save and quit Melvor before restoring the loader.' >&2
    exit 1
fi
preserved="$snapshot/replaced-development-$(date +%Y-%m-%d_%H-%M-%S).app"
[ ! -e "$preserved" ] || { echo 'The preservation destination already exists.' >&2; exit 1; }
mv "$melvor_app" "$preserved"
if ! ditto "$snapshot/Melvor2.app" "$melvor_app"; then
    echo "Copy failed. Your previous app is preserved at: $preserved" >&2
    exit 1
fi
echo "Restored the app and its saved signature. Development app preserved at: $preserved"
echo 'Save data and profile assignments were not rolled back.'
