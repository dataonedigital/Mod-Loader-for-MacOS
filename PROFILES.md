# Save-linked mod profiles

This fork adds a loader-owned Mod Profiles window (F1 and a button on character selection),
per-save profile dropdowns on each character card, a zero-external-mods profile, and a Steam restart when the required mod
set differs. It targets the native Mac build of game 0.11.9 / Godot 4.8.

## Using profiles

1. Launch through Steam. Ordinary launches start with **No Mods**.
2. Click **Mod Profiles** (top right of character selection, or F1) to create a profile:
   name it, tick the mod packages it should load, and save.
3. Each character card has a profile dropdown. Pick a profile there. The last entry,
   **Manage profiles…**, opens the same window. A card shows `(restart)` when its
   profile needs a different mod set than the running session.
4. Press Load as usual. If the mod set is different, approve **Restart & Continue**.
   Cancelling leaves the character unopened.
5. A **Loading mod profile: …** screen covers the switch. The game restarts with the
   profile's mods and presses Play on the character for you (see "Restart modes").
All existing, imported, copied, or newly created saves without assignments default to
No Mods. Assignments use the save UUID and a hash of the active account/storage context,
not the character name or slot index. A cloud account change gets its own context.
Profile data remains local to this Mac; Steam Cloud does not synchronize it.

No Mods runs the loader's profile controls and log, but **no external DLLs**. This
includes skipping demoMod, Mod Viewer, and Backup Saver. Keep independent save backups.
The game can still synchronize its own saves normally.

Mod Viewer is not required and is not loaded by No Mods. Its DLL-moving and
frame-disabling controls can contradict the selected profile, so enable or disable mods
through profiles instead. Other public mod API names and the loader's assembly identity
remain compatible.
Profile edits do not hot-unload running mods. Renames do not require a restart; changing
the selected packages or their binary contents does. Missing mods, unknown profile IDs,
configuration errors, and failed mod initialization block character entry instead of
silently falling back. New characters are created only from a No Mods session; assign
a different profile afterwards from character selection.

Mod Profiles also lists **Mod windows in this session**: one button per window the loaded
mods registered (for example Action Queue, Multitask), with its hotkey. This replaces
Mod Viewer's list. Most mod windows need a character open first.

## Restart modes
- **Classic (default).** The game exits through its normal quit handler, a helper waits
  for the process to end, then opens the game through Steam. The loading screen shows
  until the character is open.
- **Seamless (experimental, off by default).** Tick *Seamless profile switching* in
  Mod Profiles. The old copy stays on screen while a second copy starts directly with
  `SteamAppId` set, copies the window position, opens the character and writes
  `handover-ready.json`. The old copy then quits. If the new copy does not confirm within
  60 seconds, the launch fails, or the window is full screen, the old copy stays open or
  the classic restart is used. The old copy keeps blocking saves until it quits.

The seamless mode relies on Steam tolerating a second process of the same game. Steam
does not document this. See `docs/mod-profiles-evidence.md` for what was observed.

## Files and recovery

All paths below are under `~/Library/Application Support/MelvorModLoader/`:

| Path | Purpose |
| --- | --- |
| `profiles/profiles.json` | Versioned profile definitions and save assignments in one atomic document |
| `profiles/profiles.json.bak` | Previously validated configuration for explicit recovery |
| `profiles/restart.json` | One-use, ten-minute restart request |
| `profiles/restart.last.json` | Consumed restart request, retained for diagnosis |
| `profiles/restart-helper.log` | Steam relaunch diagnostics (classic restart) |
| `profiles/settings.json` | Loader options, such as `SeamlessSwitching` (default off) |
| `profiles/handover-ready.json` | Written by the new copy during a seamless switch, then deleted |
| `ModLoaderForMacOS.previous.log` | The log of the previous start, kept because a second copy rewrites the log |
| `ModLoaderForMacOS.log` | Profile, mod-loading, and guard diagnostics |

Combining assignments and definitions in one file prevents a partial write from
updating one without the other. The previous valid document is preserved before an
edit. A damaged document blocks saves; the Profiles window can explicitly restore the
last-known-good copy and preserve the rejected document. Unsupported schema versions
are not silently rewritten.

Restart requests are consumed before optional mod initialization, including on failure.
The loader presses Play automatically only when exactly one card matches the requested
save; it never picks between several revisions. Relaunch failure
can be recovered by manually starting the game through Steam within ten minutes.
The helper stops waiting after two minutes if the old game has not exited.

Emergency bypass: the upstream `safe-mode` file still skips the entire optional loader
UI/mod stage. It does not enforce save assignments. Removing `override.cfg` bypasses the
loader itself; neither action undoes changes previously saved by mods.

## Development

From this checkout:

```bash
bash scripts/build-dev.sh
# Save and quit the game first:
bash scripts/install-dev.sh
```

The build script uses the locally installed SDK in `../.tools/dotnet`, falling back to
`dotnet` on PATH. Set `MELVOR_DOTNET` or `MELVOR_APP` to override those paths. Install
snapshots the app, save data, and loader data before replacing the managed loader DLLs
and re-signing. It leaves the upstream runtime and override in place.

To restore an app snapshot:

```bash
bash scripts/restore-loader.sh '/absolute/path/to/loader-dev-backups/snapshot'
```

This restores the app, preserving the replaced development app, without rolling back
save data or profiles. The ordinary upstream installer still installs the packaged
upstream components; use the development scripts for this fork.

## Mod packages and dependency declarations

One directory directly under `mods` is a package. Flat managed DLLs also appear as
individual packages. A directory's top-level DLLs are entry candidates; its other DLLs
can resolve as dependencies. Excluded flat DLLs are not exposed through the loader's
dependency resolver. Native binaries and managed DLLs contribute to the session hash;
ordinary mod settings files do not. Symlinked packages are rejected.

Optional `loader-profile.json` inside a package may contain:

```json
{ "requires": ["AnotherPackageFolder"] }
```

Those packages must be explicitly selected. There is no universal dependency manifest
for legacy mods, so undeclared dependencies may still fail initialization. Package names
remain installation-local identifiers: renaming a folder requires updating its profile.

## Integration boundaries

The game adapter wraps the complete save-selection event before the original game's
handler. Normal saves, alternative revisions, backups, and character creation pass
through guards. It validates expected subscribers, keeps the menu disabled until armed,
and disables an affected menu if its wiring fails an integrity check.

This is not a security sandbox for arbitrary third-party mods. Mods have broad in-process
access and may mutate game behavior outside the normal UI. Game updates can change the
private members used by this adapter. Cloud account identity currently needs the
0.11.9 authentication layout; an unknown layout blocks entry with a diagnostic.

The optional `PROFILE_VALIDATION` compilation symbol includes an opt-in, synthetic-save
integration fixture for testing the real selection guard and Steam restart round trip.
It is compiled out of ordinary builds. It never intentionally allows a character load.
Regression checks run without Godot in `Tests/Profiles.Tests.csproj`.

## Tests and validation
`dotnet test Tests/Profiles.Tests.csproj` runs 39 xUnit tests (no game or Godot needed;
`scripts/build-dev.sh` runs them before building). CI runs the same command on every push to main and every pull request
and then builds the loader. The summary of real-game runs, Steam Cloud observations and
known gaps is in `docs/mod-profiles-evidence.md`; the design is in
`docs/mod-profiles-overview.md`.
