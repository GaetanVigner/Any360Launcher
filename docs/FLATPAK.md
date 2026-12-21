# Flatpak (Linux, SteamOS)

The Open edition as a Flatpak bundle, `Any360Launcher_<version>_x86_64.flatpak`: the way to install the launcher on a
Steam Deck (SteamOS 3 has a read-only system and no `apt`) and on any Linux desktop with Flatpak. Installing,
Gaming Mode and the checks to run on a Deck: Any360's `docs/STEAMDECK.md`.

    flatpak install --user ./Any360Launcher_0.3.2_x86_64.flatpak
    flatpak run io.github.gaetanvigner.any360launcher

## Build

`tools\ci\build-local.ps1 -Platforms linux -Editions Open -Flatpak` (or `tools/ci/build-linux.sh --flatpak`): after
the Open edition's AppImage and `.deb`, `packaging/flatpak/io.github.gaetanvigner.any360launcher.yml` is built with
flatpak-builder from what was just built (the Tauri shell and the NativeAOT library, copied as they are: NetVue's
private packages and NativeAOT stay out of the Flatpak build), and bundled with Flathub as the runtime's repository.
The build user needs flatpak-builder and `org.gnome.Sdk//51` from Flathub (`tools/ci/setup-linux.sh` installs both).

- Runtime: `org.gnome.Platform//51`, which has WebKitGTK 4.1 (Tauri 2's), GTK 3, libsoup 3, and what the ports
  need (Vulkan loader, Wayland/X11, PulseAudio, libudev, a GCC 15 C++ runtime).
- `/app/lib/any360launcher/`: the shell executable beside `Any360Launcher.Open.so`, `wwwroot` and `Window.json`
  (NetVue's shell loads the library from its executable's folder); `/app/bin/any360launcher` links to it.
- zenity 4.2 is built in: the launcher's file dialogs call zenity or kdialog, and the runtime has neither (checked:
  `zenity --version` runs in the sandbox). Inside a Flatpak, GTK 4 hands its file dialogs to the desktop portal
  (to check on a Deck, Any360's `docs/STEAMDECK.md`).
- `appstream-compose: false`: Ubuntu 22.04's flatpak-builder (1.2) runs `appstream-compose`, which current SDKs no
  longer have. `build-linux.sh` writes the AppStream catalog itself from the metainfo
  (`/app/share/app-info/xmls/<app id>.xml.gz`, with the 128x128 icon cached beside it), and `flatpak build-bundle`
  puts it in the bundle. Discover's Launch button starts the app through that catalog's launchable (the desktop
  entry): launcher 0.3.3's bundle had no catalog, and Discover installed it but its Launch did nothing.
- `no-debuginfo`, `strip: false`: the binaries are shipped as built (the release build is already stripped).
- Every Linux package is started once at build time (`start_check` in `build-linux.sh`: NetVue's
  `NETVUE_CHECK_LOAD=1` loads and starts the library and exits before any window): the AppImage, the extracted
  `.deb`, the Steam depot and this Flatpak (`flatpak-builder --run`). Launcher 0.3.2's AppImage and `.deb` did not
  start (the shell looked for the library beside `usr/bin`; NetVue's shell now also looks in Tauri's resource
  folder, `usr/lib/<product>`). A local build (`build-local.ps1 -NetVue <checkout>`) needs a NetVue checkout that
  has commit 6b7dbe1 (main) or c4b484d (`release/launcher-packages`); without it these checks fail.

## Permissions

| | Why |
|---|---|
| `--share=network` | the catalog and the GitHub downloads |
| `--share=ipc`, `--socket=wayland`, `--socket=x11` | the window, and the games' (X11 too: Gaming Mode's gamescope is an Xwayland session) |
| `--socket=pulseaudio` | the games' sound |
| `--device=all` | the GPU (Vulkan) and the controllers, for the games the launcher starts |
| `--filesystem=/run/media` | the microSD card and USB drives, for an install folder there |

Nothing else of the home folder. The launcher's data is the sandbox's: settings in
`~/.var/app/io.github.gaetanvigner.any360launcher/config/Any360Launcher`, Any360's titles folder (the default install
folder: the Flatpak's own folder under `/app` is read-only) in `~/.var/app/io.github.gaetanvigner.any360launcher/data/Any360/titles`.
A folder outside these: `flatpak override --user --filesystem=<folder> io.github.gaetanvigner.any360launcher`; a
file or folder chosen in a dialog should come through the portal as a `/run/user/<uid>/doc/...` path (not checked
on a Deck yet).

## Games run inside the sandbox

A game the launcher starts runs inside the launcher's sandbox, as its child process (`GameRunner`, as on every
other system), on the GNOME runtime. `flatpak-spawn --host` was rejected:

- it needs `--talk-name=org.freedesktop.Flatpak`, which lets the app run anything on the host: no sandbox left;
- the game would run on SteamOS's own libraries, a different system on every update, instead of one fixed runtime
  the ports are checked against;
- the launcher follows its game's process (Playtime, running state, quit first): a host process is behind a proxy;
- the game's user data folder (saves, screenshots, achievements) would be the host's while the launcher reads the
  sandbox's.

What it costs: the games get the launcher's permissions (the list above, already what a game needs), and a port's
Linux build has to run on the runtime: built on Ubuntu 20.04 (glibc 2.31), it needs nothing the runtime lacks
(checked in WSL: no missing library in the sandbox for Mirror's Edge's build, and its start script keeps the
runtime's newer C++ library rather than the zip's `lib/`).
