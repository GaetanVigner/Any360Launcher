# Any360 Launcher

The cross-platform launcher for the games ported with **Any360**. It gives you a Steam-like library and a page per
game (playtime, achievements, screenshots, GitHub updates). It has a desktop mode and a controller-driven Big Picture
mode. Saves stay local or use the platform's cloud. Everything runs without any dedicated server.

![The library](docs/screenshots/library.png)

## What it does

- **Library and game pages**: recent games, your whole collection, and per game the playtime, Xbox achievements
  (unlocked, to get) and the screenshots taken in game with F5.

  ![A game's page](docs/screenshots/game.png)

- **Store**: the ports made with Any360 (Crackdown, The Simpsons Game, Test Drive Unlimited, Call of Duty: Black Ops,
  Mirror's Edge). You download the port, then activate it with your own disc image (.iso). The game itself is not
  provided.

  ![The Store](docs/screenshots/store.png)

- **Controls**: remap the buttons on a drawing of the Xbox 360 controller, shown with your pad's own button images
  (Xbox, PlayStation, Switch, Steam).
  - Use one layout for every player, or one per split-screen player (1 to 4, each with a number and a colour).
  - A button bound twice shows in red, and the layout cannot be saved until it is fixed.
  - A player can join with the keyboard and mouse, like connecting another pad.

  | Controller | Keyboard and mouse |
  |---|---|
  | ![Controls, controller](docs/screenshots/controls.png) | ![Controls, keyboard and mouse](docs/screenshots/keyboard.png) |

- **Big Picture**: the whole launcher full screen, driven with a controller (or the arrows, Enter and Escape),
  including the settings and the Controls page.

  | Home | Controls |
  |---|---|
  | ![Big Picture](docs/screenshots/bigpicture.png) | ![Big Picture controls](docs/screenshots/bigpicture-controls.png) |

- **10 languages**: English, French, Spanish, German, Portuguese, Chinese (Simplified and Traditional), Japanese,
  Korean and Russian. The launcher follows the system's language, or the one chosen in Options › Interface.

The screenshots show version 0.3.0 in French.

## Download

The latest build is in [Releases](https://github.com/GaetanVigner/Any360Launcher/releases/latest):

- a Windows 10/11 installer;
- for Linux and the Steam Deck, a Flatpak ([docs/FLATPAK.md](docs/FLATPAK.md)); an AppImage and a .deb
  (WebKitGTK 4.1: Ubuntu 22.04+) as well.

Every file is GPG-signed. The release notes say how to check the signatures.

## Repository

Built with [NetVue](https://github.com/GaetanVigner/NetVue) (.NET + Vue, shipped through Tauri + NativeAOT).

| Folder | Contents |
|---|---|
| [`docs/ROADMAP.md`](docs/ROADMAP.md) | principles, target architecture, phases 0 → 7 |
| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | core, modules, extension points, editions |
| [`app/`](app/) | the launcher: .NET + Vue core, modules, Open, Standalone and Steam editions |
| [`design-system/`](design-system/README.md) | `@any360/ui`: daisyUI `any360` theme, Vue components, showcase |
| [`brand/`](brand/) | Any360 and Any360 Launcher logos (in progress) |
| [`tools/ci/`](tools/ci/) | builds and signs the releases (`build-local.ps1`, `sign-release.sh`) |

## License

License: [GNU Affero General Public License v3.0](LICENSE) for this project's own code. Third-party components keep their own licences; game data and assets belong to their owners and are not included.
