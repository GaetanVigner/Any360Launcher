# Shipping the Steam edition

The Steam edition (`app/editions/Steam`) is the Open edition plus an
`edition.json`. It is one Steam app: the launcher. Players start it from
Steam and it runs every Any360 game they added.

## What Steam gives, with no server of ours

| Need | How |
|---|---|
| Saves on every device (the "meta-save") | **Steam Auto-Cloud** uploads the folder `{data}/steam-cloud`. The Saves module keeps every game's latest save there (`any360-saves.json` + one zip per game). |
| Big Picture on Steam Deck / TV | Steam sets `SteamDeck=1` or `SteamTenfoot=1`, the core reports it (`GET /api/launcher/environment`), the Big Picture module opens itself. Option: Options › Interface. |
| Updates | Steam updates the launcher; games keep coming from their GitHub releases. |

No Steamworks SDK is linked: Auto-Cloud is configured on the Steamworks site,
not in code.

## Steamworks setup (once)

1. Create the app and one depot per OS (Windows, Linux, macOS).
2. **Installation › General**: launch option `any360launcher-steam.exe`
   (Windows), `any360launcher-steam` (Linux, macOS).
3. **Steam Cloud › Auto-Cloud**: quota (a few hundred MB: every game's save),
   and one root per OS, pattern `*`, recursive:

   | OS | Root | Subdirectory |
   |---|---|---|
   | Windows | `WinAppDataRoaming` | `Any360Launcher/steam-cloud` |
   | Linux / Steam Deck | `LinuxXdgConfigHome` | `Any360Launcher/steam-cloud` |
   | macOS | `MacHome` | `.config/Any360Launcher/steam-cloud` |

   These are where the launcher's data folder is (`LauncherPaths.DataRoot`:
   .NET's `ApplicationData`). Check them in the Steamworks root list before
   publishing: a wrong root means no cloud saves, silently.
4. **Steam Deck compatibility**: controller support "full"; the launcher opens
   in Big Picture by itself there.

## Uploading a build

CI builds the depot content: artifacts `steam-depot-win-x64`,
`steam-depot-linux-x64`, `steam-depot-osx-arm64` (workflow CI, for tags and
manual runs). Unpack them into `tools/steam/content/{windows,linux,macos}/`, put your
ids in `app_build.vdf` and `depot_*.vdf`, then with your Steamworks account:

```bash
steamcmd +login <account> +run_app_build "$(pwd)/app_build.vdf" +quit
```

The build lands on the default branch unpublished; set it live from
Steamworks. Credentials stay with you: nothing in this repository or in CI
logs in to Steam.

## Open questions

- Valve's position on a free launcher of recompiled games (see the roadmap):
  ask before paying for the app.
- Steam Cloud quota per user vs. the size of every game's saves: the launcher
  sends one zip per game; large saves may need a per-game opt-out
  (`savesSyncFolder` empty for that game).
