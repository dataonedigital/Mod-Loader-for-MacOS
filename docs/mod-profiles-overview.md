# Mod profiles: overview

Mod profiles let each Melvor Idle 2 character run with its own set of mods, including
none. A profile is a named list of mod packages. Each save is assigned one profile. A
character only opens when the mods running in the game match its profile. If they do not,
the loader switches the game to the right set and opens the character.

## Why a switch needs a new game process

The loader loads mod DLLs once at startup, before a character is chosen. A loaded mod can
hook events, add UI or change game state, and nothing records those changes, so the loader
cannot take a mod back out. The mod set is fixed for the life of the process. Changing it
means starting a new process. The work in this change is making that switch safe and
unobtrusive.

## What the player sees

| Where | What |
| --- | --- |
| Character card | A dropdown with every profile and **Manage profiles…**. Shows `(restart)` when the profile needs a different mod set than the running one |
| Character selection, top right | **Mod Profiles** button (also F1) opens the profile editor |
| Pressing Load with a different mod set | A dialog: current session, required profile, packages. **Restart & Continue** or **Cancel** |
| During a switch | A full-screen **Loading mod profile: …** screen, then the character opens by itself |
| Log | A summary block and `[Mod Profile: …]` on every mod line |

New, imported and unassigned saves use **No Mods**, a built-in profile that loads no
external DLL. Newly installed mods are never added to an existing profile automatically.

## How the pieces fit

```mermaid
flowchart TD
    A[Game starts] --> B[ProfileRuntime reads profiles.json and any restart ticket]
    B --> C[Loader loads only the session profile's mods]
    C --> D[GameProfileAdapter wraps Load, backup load and new character]
    D --> E{Player presses Load}
    E --> F{Session mods equal the character's profile mods?}
    F -- yes --> G[Original game handler runs, character opens]
    F -- no --> H[Restart dialog]
    H -- Cancel --> E
    H -- Restart and Continue --> I[Write restart ticket, show loading screen, start new process]
    I --> A
```

| File | Role |
| --- | --- |
| `Profiles/ProfileStore.cs` | Profiles and save assignments; atomic writes; last-known-good copy |
| `Profiles/ModCatalog.cs` | Scans mods, resolves a profile to exact files and a fingerprint, `NeedsRestart` |
| `Profiles/RestartTicket.cs` | One-use request that carries the target profile and save across a restart |
| `Profiles/EventGate.cs` | Runs the game's own handler only when a check allows it |
| `Profiles/GameProfileAdapter.cs` | The only code that knows the game's save-selection types |
| `Profiles/ProfileRuntime.cs` | Session state, allow or block, both restart modes |
| `Profiles/ProfileWindow.cs` | Profile editor and restart dialog |
| `Profiles/LoadingOverlay.cs` | The loading screen |
| `Profiles/LoaderSettings.cs` | Options such as seamless switching |
| `LogFormat.cs` | Text of the profile-aware log lines |

Assignments are stored outside the save files, keyed by the save's UUID plus a hash of the
account and storage context, so renaming a character or moving it in the list keeps its
profile.

## The two restart modes

**Classic.** The game quits through its normal handler, a helper script waits for the
process to end, and Steam starts the game again. Measured gap: about 4 seconds with no
window.

**Seamless (experimental, off by default).** The old window stays up until the new copy is
ready.

```mermaid
sequenceDiagram
    participant Old as Old copy
    participant New as New copy
    Old->>Old: Block saves, show loading screen
    Old->>New: Write restart.json (profile, save, window), launch with SteamAppId set
    New->>New: Read ticket, load profile's mods, copy window position
    New->>New: Show loading screen, arm save guards
    New->>Old: Write handover-ready.json (same nonce)
    New->>New: Press Play on the requested character
    Old->>Old: Delete ready file, quit normally
```

Safeguards: the old copy never writes saves again, it waits at most 60 seconds, and any
failure leaves the old copy open or uses the classic restart. Full-screen windows always
use the classic restart.

## Guarantees and limits

- A character cannot open with the wrong mods through Load, load from backup, or create
  character. If the game's save-selection wiring is not what the loader expects, entry is
  blocked and an error is shown.
- A missing mod, a changed mod file, a damaged configuration or a mod that fails to
  initialize blocks entry instead of falling back to No Mods.
- This is not a sandbox. A loaded mod can still do anything inside the game process.
- It targets the native Mac build of game 0.11.9. A game update can change the private
  members the adapter reads, in which case entry is blocked, not allowed.
- Profile data is local to the Mac and is not synchronized by Steam Cloud.
