# Mod profiles: evidence

What was run, what was seen, and what was not tested. Run on one Apple Silicon Mac,
macOS 27, Melvor Idle 2 0.11.9-alpha.6 (native build), Steam, December 18, 2026.

## Unit tests

39 xUnit tests in `Tests/`, run by `dotnet test` locally and by `.github/workflows/tests.yml` in CI. As a sanity check, inverting the restart-needed comparison made 5 of them fail.

`bash scripts/build-dev.sh` runs the unit tests without Godot, then builds with 0 warnings and
0 errors.

| Area | Checks |
| --- | --- |
| Event gate | A denied selection never reaches the game handler; an allowed one reaches it once; an unexpected subscriber and a changed binding are detected |
| Store | Unassigned saves default to No Mods; assignments persist and stay per save; No Mods cannot be edited or imitated; an assigned profile cannot be deleted silently; another account does not inherit assignments; a malformed file blocks writes and can be restored from the last-known-good copy |
| Catalog | Mod Viewer is not selectable; No Mods selects no DLLs even when mods are installed; a rename needs no restart; changed mod bytes need a fresh process; ordinary mod settings writes do not; a declared missing dependency or missing DLL blocks the profile; nested symlinks and paths outside a package are rejected |
| Restart ticket | Keeps the exact save; consumed once; expired and malformed tickets are rejected and quarantined |
| Restart needed | Same profile: no. Different name, same mods: no. Fewer mods: yes. No Mods while mods run: yes. Missing profile: yes |
| Log format | Prefix, `Loaded 0 mods`, singular for one mod, list of every mod |
| Handover | Ticket keeps window position, size and nonce; a classic ticket is not a handover; seamless is off by default, persists, and a broken settings file falls back to off |

## Runs in the real game

1. **Guards and No Mods.** From the earlier validation run (not repeated for this write-up). With the existing characters, all defaulted to No Mods and the
   guards armed. An opt-in fixture sent synthetic selections through the real game event;
   the mismatched normal-save, backup and new-character paths were blocked before a save
   became active. Save-file hashes matched the pre-test snapshot afterwards.
2. **Classic restart, assigned profile.** Log excerpt of the new session:

   ```
   [12:24:12] Mod Loader for MacOS 1.1.0-dev.1 starting
   [12:24:13] Profile session: Development (...), 2 package(s)
   [12:24:15] Opening requested character 6749e509-... after profile restart.
   [12:24:15] Profile guard allowed save 6749e509-...: Development
   ```

   The restart ticket was written at 12:24:08, the new process started at 12:24:12 and
   the character was open at 12:24:15.
3. **Seamless switch, first attempt failed safely.** The new copy did not write its ready
   file because of a bug (a call that was not wired in). The old copy waited 60 seconds,
   then logged `Handover: the new copy did not confirm in time. Staying in this copy.`
   and showed a message. That is the timeout fallback working as designed.
4. **Seamless switch, after the fix.** Real output:

   ```
   [12:46:16] [Mod Profile: Speed Demon] [demoMod] Hello from demoMod! The starter mod loaded successfully.
   [12:46:16] [Mod Profile: Speed Demon] Loaded mod: demoMod (demoMod.dll)
   [12:46:16] [ Mod Profile: Speed Demon ]  Loaded 1 mod: demoMod
   [12:46:19] Handover: new copy ready; old copy may close.
   [12:46:19] Opening requested character 6749e509-... after profile restart.
   [12:46:19] Handover: new copy confirmed; closing this copy.
   ```

   The old window closed by itself, the character opened, and the tester reported a small
   flicker and no blank gap.

## Two copies and Steam Cloud

Observed with `open -n` on the game while a first copy sat at character selection:

- Launched through Steam, the second copy started and then quit about 5 seconds later.
  Steam logged `LaunchApp failed with AppError_16` while waiting on the previous process.
- Launched directly with `SteamAppId` and `SteamGameId` set, the second copy ran normally
  and reached character selection. Five `.sav` files had identical SHA-256 hashes before
  and after.
- Steam switched its tracked process for the game to the newer copy
  (`Game process updated ... ProcID 8374`). The cloud upload of changed saves ran once, when
  that tracked process exited, and finished `Upload complete, result OK`. Closing the
  first copy produced no Steam event.
- A task started in the second copy was still running after both copies were closed and the
  game reopened.

## Not tested

- Full-screen windows, several displays, other macOS versions, Intel Macs.
- Game versions other than 0.11.9-alpha.6.
- Mods other than demoMod and Backup Saver.
- Steam Cloud with saves changed on another computer, or a cloud conflict during a switch.
- Steam playtime and overlay behavior with two processes.
- What Steam app ID 2371090 is. A cloud sync for it ran when a second copy started and
  transferred nothing.
- Windows and Linux. The Steam restart and the handover are macOS only.
- The loading screen is a plain dark panel, not a Melvor image.

## Risk summary

The profile guard and classic restart use only the game's own entry points and Steam's
normal launch. The seamless mode depends on Steam tolerating a second process of one game,
which Steam does not document, so it is opt-in and falls back to the classic restart.
