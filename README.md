<a href="https://discord.gg/jFWUQeFjeZ"><img src="https://cdn.simpleicons.org/discord/5865F2" height="28" alt="Discord"></a>

# Mod Loader for MacOS

> **Development fork:** this checkout adds save-linked mod profiles and a built-in
> profile manager. See [PROFILES.md](PROFILES.md) for current behavior, testing,
> installation, and rollback. The upstream README below describes the original
> release; its Mod Viewer requirement and load-every-mod behavior are superseded
> by profiles in this fork.

An independent C# mod loader for **Melvor Idle 2** (Steam), packaged for macOS on Apple Silicon and Intel.
Tested with game **0.11.9-alpha** (16 December 2026 update).

> **macOS only.** This loader does not support Windows. For Windows, use
> [Melvor Mod Loader by falorfrozen](https://github.com/falorfrozen-cmd/MelvorModLoader).

It implements the same public mod API as Melvor Mod Loader (`IMod`, `ModContext`, `GameAccess`,
`ModWindow`, `Hotkeys`) so existing mod DLLs load without being rebuilt. The implementation is
new; it is **not** the original Melvor Mod Loader.

## What it does

- Loads every DLL under `mods` (flat or one folder deep).
- A broken mod is logged and skipped; the game and other mods keep running.
- Raises `ModContext.Frame` once per rendered frame, and pauses it while the game computes
  offline progress.
- Shows a blue status line at the bottom-left for 15 seconds with the loader version and mod
  count, then fades it out.
- The top-bar **Mods** button or **F1** opens **Mod Viewer** (F2 also works). Mod Viewer is part
  of the loader, so it cannot be disabled. If it is missing, the loader reports an error and
  needs to be reinstalled.
- Includes **Backup Saver**, which copies the save files to
  `~/Library/Application Support/MelvorModLoader/backups` after startup and each save, keeping
  the five newest copies.
- Uses Godot's own `override.cfg` mechanism: the loader starts first, then starts the game's
  untouched managed code. No game file is modified or replaced.
- On macOS, mods, settings, and logs live in `~/Library/Application Support/MelvorModLoader`,
  outside the signed `.app`, so game updates do not delete them.
- **Safe mode:** create an empty file named `safe-mode` in
  `~/Library/Application Support/MelvorModLoader` to start with mods, Mod Viewer, hotkeys, and
  the status line turned off. Delete the file to turn them back on.

## Install (macOS)

No installer `.app` is included. The package uses a readable `.command` script instead:

1. Quit Melvor Idle 2.
2. Unzip the package.
3. Double-click **Install Mod Loader for MacOS.command**.
4. Start Melvor Idle 2 from Steam.

If macOS blocks the `.command`, right-click it -> **Open**, or run `bash install.sh` from
Terminal in the unzipped folder.

The script finds the game, copies the loader into the app, installs the required
Mod Viewer, and re-signs the bundle ad-hoc. You do not need to find `Contents/MacOS`
yourself: the script copies the loader into `Contents/Resources` and writes
`override.cfg` into `Contents/MacOS`. You can read the `.command` and `install.sh` before
running them. The bundle is `Melvor Idle 2.app` in most builds and `Melvor2.app` in some Steam
builds; both work. If the game is somewhere else:

```bash
bash install.sh "/path/to/the game.app"
```

If you prefer to copy the files yourself (or use the Nexus manual package), see
[`macos/README-MACOS.txt`](macos/README-MACOS.txt). `Contents/MacOS` is inside
the app, not loose in the Steam folder: right-click the app -> **Show Package
Contents** -> `Contents` -> `MacOS`. In the manual package, copy the inner
`data_MelvorModLoader_*` folder, not the outer `arm64`/`x64` folder, so it sits directly in
`Contents/Resources`.

## Troubleshooting

The log is `~/Library/Application Support/MelvorModLoader/ModLoaderForMacOS.log`. It records each
startup stage, so its last line shows how far startup got. Failures before the loader starts are
written there and to the temporary folder. The GitHub installer also saves its Terminal output to
`install.log` in the same folder.

Steam replaces the `.app` on each game update, so run the installer again afterwards. If an
update leaves an old `override.cfg` behind, the game can fail before the loader starts; the
installer repairs that, and removes a stale `override.cfg` if it cannot install.

- **Game does not start:** delete `Contents/MacOS/override.cfg` inside the app to run
  without the loader. If it still fails, the loader is not the cause. Reinstalling restores the
  file.
- **".NET assemblies not found":** `override.cfg` is working, but Godot cannot find the loader
  folder. `Contents/Resources/data_MelvorModLoader_<suffix>/` is missing, one folder too deep,
  or named after the other architecture. It must contain `MelvorModLoader.dll` and
  `libhostfxr.dylib`; re-run the installer if it does not.
- **"Operation not permitted" from `codesign` or `xattr`:** macOS is blocking Terminal from
  changing the app. Open **System Settings → Privacy & Security → App Management**, turn
  **Terminal** on, quit and reopen Terminal, then run the command again. Add Terminal to
  **Full Disk Access** too if it still fails.
- **`codesign` fails and names `override.cfg`:** run the same command without `--deep`
  (`codesign --force --sign - "/path/to/the game.app"`).
- **Game starts but there is no Mods button:** Mod Viewer is missing from
  `~/Library/Application Support/MelvorModLoader/mods`; it must be a folder named `ModViewer`
  containing `ModViewer.dll`.
- **Mods only:** use safe mode above; the loader still runs.
- **Launch options:** in Steam, open Melvor Idle 2 -> Properties -> Launch Options and try
  `--rendering-driver opengl3`, then `--rendering-driver mobile`.

## Compatibility

The assembly is named `MelvorModLoader` and the public types live in the `MelvorModLoader`
namespace because that is the binary contract existing mods reference. The product name and
implementation are Mod Loader for MacOS. Existing mods load unchanged; mods do not get the original
loader's code.

## License

MIT. See [LICENSE](LICENSE). Melvor Idle 2 is made by Games by Malcs; this is an unofficial fan
project and contains none of the game's files. The .NET runtime included in the package is
Microsoft's, under the MIT license.
