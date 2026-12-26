# Architecture — un cœur, des modules, des éditions

Le launcher est découpé comme NetVue le permet : **un cœur minimal** (lancer un
jeu avec ses options) et **des modules** pour tout le reste. Une **édition** est
simplement le cœur plus une liste de modules, compilés ensemble en NativeAOT
pour une coquille Tauri. Aucun `if (édition)` dans le code.

```
app/
├─ src/Any360Launcher.Core/      .NET — le cœur (toujours présent)
├─ Any360Launcher.Client/        Vue  — le cœur côté interface (+ @any360/launcher)
├─ plugins/                      les modules (chacun : .NET + bundle Vue optionnel)
│   ├─ Library/        source de jeux « bibliothèque » + grille, recherche, liste latérale
│   ├─ Playtime/       mesure les sessions, ajoute temps de jeu / dernière session
│   ├─ GitHubUpdates/  historique des releases du dépôt du jeu
│   ├─ LauncherUpdate/ le launcher se met à jour depuis ses releases signées (Open seulement)
│   └─ BigPicture/     mode manette / TV (client uniquement)
├─ editions/
│   ├─ Open/           cœur + Library, Playtime, GitHubUpdates, BigPicture, Saves, Achievements, Store, Screenshots, Controls, Content, LauncherUpdate
│   ├─ Standalone/     cœur + Achievements, Playtime, Screenshots, Controls, Content + games/<id>/ (un seul jeu)
│   └─ <Edition>/shell coquille Tauri (3 lignes de Rust + tauri.conf.json)
└─ Any360Launcher.App/           hôte de développement (Photino, modules chargés à chaud)
```

## Le cœur

**.NET (`Any360Launcher.Core`)** — `LauncherCore.AddServices` / `MapRoutes`,
appelés à l'identique par chaque édition et par l'hôte de dev :

| Route | Rôle |
|---|---|
| `GET /api/launcher/games` | tous les jeux : champs du cœur + champs ajoutés par les modules |
| `POST /api/launcher/launch {id}` | lance le jeu avec ses options |
| `GET /api/launcher/options?game=…` | options globales, surcharges du jeu, sa ligne de commande |
| `POST /api/launcher/options {game?, key, value}` | `value: null` = retour au global |
| `POST /api/launcher/activate {id, path}` | jeu `needs-disc` : copie ses fichiers depuis l'image disque ou le dossier extrait (tâche de fond) |
| `POST /api/launcher/pick` | la fenêtre système de choix de fichier (image disque) |
| `GET /api/launcher/jobs` · `POST /api/launcher/cancel {id}` | progression / annulation des activations |

- **Manifeste de jeu** ([exemple](game-manifest.example.json)) : exécutable par
  OS, arguments, et `options` — la correspondance entre une option du launcher
  et l'argument que le jeu comprend (`"fpsLimit" → "--crackdown_frame_rate={value}"`).
  Le launcher ne devine jamais la ligne de commande d'un jeu.
- **Disque** : un manifeste avec `"disc"` (`xexSha256`, `xexSize`, `excluded`,
  `folder`) est `needs-disc` tant que `<folder>/default.xex` manque ; la page du
  jeu propose alors « Activer avec le disque… » au lieu de Jouer.
  `DiscInstaller` (cœur, `src/…/Disc/` : lecteur XDVDFS, XEX/SPA, fenêtre de
  fichier, tâches) vérifie le default.xex, copie les fichiers puis lit titre et
  succès du XEX à côté du manifeste. Le module Store s'en sert aussi.
- **Chemins** : les arguments peuvent utiliser `{game}`, `{userData}` et
  `{folder}`, résolus au lancement : un jeu décompressé peut être déplacé.
- **Options** : un jeu global + des surcharges par jeu (`options.json` dans les
  données du launcher), valeur effective = `surcharge ?? global`. Sur un Steam
  Deck (`DeviceDefaults`, reconnu à sa carte mère, dans les deux modes), les
  défauts sont l'échelle de rendu 1× et le MSAA désactivé, au lieu de 2× et 4× :
  des défauts seulement, jamais enregistrés, que le joueur change comme les autres.
- **Fonctionnalités par jeu** (`GameFeatures`) : ce qu'une option d'Any360
  demande dépend de la version d'Any360 avec laquelle le portage a été construit
  (`fpsOverlay` 0.1.568, `fsr` 0.1.797, `gameLanguage` 0.1.854, `content`
  0.1.855). Le catalogue liste, titre par titre, ce que sa publication actuelle
  prend en charge (`"features"`) ; le Store le copie dans le manifeste. Le
  launcher ne passe une option qu'aux jeux qui la prennent en charge
  (`GameManifest.Supports`), et la fenêtre d'options d'un jeu grise les autres
  (« Pas encore disponible pour ce jeu »). Sans liste (jeu ajouté à la main,
  manifeste plus ancien) : tout est proposé, sauf ce qui doit être cité
  (`GameFeatures.MustBeListed`) : `guestMsaaOneSample` (0.1.1160), l'anticrénelage 2x du
  jeu dessiné en un seul échantillon, listé seulement pour les jeux où il a été
  vérifié, et `frameRate`, la limite d'images par seconde commune
  (`--any360_frame_rate`, 0.1.1529). `fpsLimit` vaut `-1` par défaut, la cadence du jeu :
  rien n'est passé ; un portage qui a son propre argument (`options`) reçoit 60.
  Sans l'un ni l'autre, le choix est grisé. Toute nouvelle fonctionnalité qui
  dépend du jeu ou de sa version passe par cette liste.

**Contrats** que les modules implémentent (enregistrés dans leur
`ConfigureServices`, résolus par le cœur au moment où il en a besoin) :

| Contrat | Exemple |
|---|---|
| `IGameSource` | Library (dossiers de l'utilisateur) ; le cœur fournit `games/` à côté de l'app |
| `ISessionObserver` | Playtime ; demain : synchro des saves, Steam rich presence |
| `IGameDetails` | Playtime ajoute `playtimeMinutes`, `lastPlayed` ; Achievements `achievements` ; Screenshots `screenshots` ; Content `dlc` |
| `ILaunchArguments` | Controls (`--any360_input_bindings=<fichier>`), ajoutés après les options d'Any360 et avant `launchArguments` |

**Client (`@any360/launcher`)** — partagé avec les bundles des modules par la
même technique que `vue` dans NetVue (global + shim d'import map, voir
`Any360Launcher.Client/vite.shims.ts`) : `games`, `refresh`, `launch`,
`getOptions` / `setOption`, `openOptions`, `notify`, `registerSection`,
`activate` / `followActivation` / `activations`, `jobText` / `jobPercent`.
`@any360/ui` est partagé de la même façon : une seule instance du design system.

## Points d'extension de l'interface

| Point | Type | Utilisé par |
|---|---|---|
| `LauncherHome` | remplacement de composant (`/`) | Library (la grille) — sinon le cœur ouvre le seul jeu ou liste les jeux |
| `GameSidebar` | remplacement de composant | Library (la liste à gauche d'une page de jeu) |
| `launcher.game-sections` | extension (prop `game`) | Achievements (5), Screenshots (6), Content (7), GitHubUpdates (10), Saves (20) |
| `launcher.navbar-actions` | extension | BigPicture (son bouton) |
| `launcher.options.interface` | extension | BigPicture (« Big Picture avec une manette »), Saves, LauncherUpdate (version, mises à jour) |
| `launcher.notices` | extension (prop `tv`) ; sous la barre du haut, et dans l'en-tête de Big Picture (`tv`), où ses boutons `data-nav` sont atteints à la manette | LauncherUpdate (« Any360 Launcher x.y.z est disponible ») |
| `launcher.options.controls` | extension (prop `game`) ; l'onglet n'apparaît que rempli | Controls (la page de remap) |
| `registerSection()` | onglet de la barre du haut | Library (« Bibliothèque ») |
| route `meta.fullscreen` | écran sans barre | BigPicture (`/bigpicture`), Controls (`/bigpicture/controls`) |

Les données ajoutées par un module (temps de jeu, succès) s'affichent quand
elles existent : sans Playtime, le hero n'a simplement pas de statistique.

## Éditions

| Édition | Modules | Distribution |
|---|---|---|
| **Standalone** | Achievements, Playtime, Screenshots, Controls, Content (cœur + le jeu dans `games/<id>/`) | dans la release de chaque portage : `<Repo>-<tag>-windows-x64-standalone.zip`, fait par Any360Catalog `tools/package_standalone.py` |
| **Open** | Library, Playtime, GitHubUpdates, BigPicture, Saves, Achievements, Store, Screenshots, Controls, Content, LauncherUpdate | open source ; sauvegardes locales, synchro vers un dossier au choix ; se met à jour seul (voir plus bas) |
| **Steam** | Open sans LauncherUpdate + `edition.json` (synchro vers `{data}/steam-cloud`, Big Picture sur Steam Deck) | uniquement sur Steam, qui le met à jour : [`tools/steam/README.md`](../tools/steam/README.md) |
| **Cloud** *(à venir)* | Open + modules d'un dépôt séparé, éventuellement privé/payant | — |

Ajouter une édition : un dossier `editions/<Nom>/` avec son `.csproj` (liste de
`<NetVuePlugin>`), `TauriApp.cs` (deux lignes), `shell/`, et au besoin un
`edition.json` : son nom et ses valeurs d'options par défaut (`{data}` = dossier
de données du launcher), placées entre les défauts du cœur (et de la machine) et les choix de
l'utilisateur. Un module qui vit
dans un autre dépôt s'ajoute de la même façon, par référence de projet ou de
package.

```bash
dotnet publish editions/Open -c Release -r win-x64 -o publish/Open
cargo build --release --manifest-path editions/Open/shell/Cargo.toml
```

Mesuré (Windows x64) : bibliothèque NativeAOT **5,0 Mo** pour Standalone,
**8,3 Mo** pour Open (le client HTTP de GitHubUpdates en est l'essentiel).

## Sauvegardes (module Saves)

Un manifeste déclare le dossier de sauvegarde du jeu (`"saves"`, relatif au
manifeste, absolu, `~` ou variables d'environnement). Le module :

- prend un **instantané** (zip) avant et après chaque session, et avant toute
  restauration ou téléchargement ; les 20 derniers sont gardés
  (`{data}/saves/<id>/snapshots`), un instantané identique au précédent n'est
  pas repris ;
- **synchronise** avec le dossier de l'option `savesSyncFolder` (la
  « méta-save » : `any360-saves.json` + un zip par jeu). Une plateforme envoie
  ce dossier : Steam Auto-Cloud pour l'édition Steam, ou n'importe quel dossier
  synchronisé. Synchro à trois voies contre le dernier état synchronisé :
  seul le local a changé → envoi ; seul le dossier → récupération ; les deux →
  les deux sont gardés (la copie du dossier devient un instantané « conflit »,
  la sauvegarde locale gagne). Rien n'est jamais perdu.

| Route | Rôle |
|---|---|
| `GET /api/Saves/state?id=` | suivi ?, dossiers, instantanés, dernier résultat de synchro |
| `POST /api/Saves/snapshot {id}` | instantané immédiat |
| `POST /api/Saves/restore {id, name}` | restaure (l'état courant est d'abord sauvegardé) |
| `POST /api/Saves/sync {id}` | synchronise maintenant |

Le cœur appelle `ISessionObserver.Starting` juste avant de lancer le processus
(implémentation par défaut vide) : c'est là que Saves récupère la sauvegarde
la plus récente.

## Environnement

`GET /api/launcher/environment` : édition, OS, lancé par Steam
(`SteamAppId`, `SteamClientLaunch`), mode TV (`SteamDeck`, `SteamTenfoot`,
`SteamGamepadUI`). Le module BigPicture s'ouvre seul en mode TV (option
`bigPictureOnTv`).

B (Échap) ne quitte jamais Big Picture : il ferme une fenêtre, puis revient à la
carte du jeu choisi. On en sort par le menu (Start, ou son bouton dans
l'en-tête) > « Quitter Big Picture », comme sur Steam.

La navigation (`useSpatialNav`) est celle d'un menu de jeu, par l'ordre des
éléments et jamais par leur position à l'écran :

- **Couches** (`data-nav-layer`, ou une fenêtre ouverte) : A entre dans la couche du
  dessous (`data-nav-enter`), et seul B en sort (`data-nav-back`), une à la fois.
- **Lignes** : haut / bas passent d'une ligne à la suivante, sans en sauter. Une rangée
  (`data-nav-line` : jeux, barre de boutons) se parcourt avec gauche / droite et
  garde sa place : droite puis gauche ramène au point de départ.
- **Réglages** (`data-nav-row`) : la ligne entière est choisie, gauche / droite changent sa
  valeur (`OptionChoice` : pas de liste déroulante), X revient au réglage global. Un
  champ de texte, plusieurs boutons ou un titre du magasin forment une couche.

Le plein écran est celui de la fenêtre, demandé à la coquille NetVue
(`/__netvue/window/fullscreen/on`). Avec celui de la page, WebKitGTK garde Échap (que
Steam envoie pour B) et quitte le plein écran sans pouvoir le reprendre.

## Mise à jour du launcher (module LauncherUpdate)

L'édition Open se met à jour depuis les releases GitHub du launcher. Le module
n'est que dans `editions/Open` : l'édition Steam est mise à jour par Steam, un
launcher Standalone avec la release de son jeu (aucun `if (édition)`).

**Version installée** : `LauncherVersion.Current` (cœur), lue au build dans
`editions/Open/shell/tauri.conf.json` (le numéro qu'une release change déjà) ;
aussi dans `GET /api/launcher/environment` (`version`).

**Recherche** (`POST /api/LauncherUpdate/check {auto}`) :

1. `https://github.com/GaetanVigner/Any360Launcher/releases/latest` répond une
   redirection vers le tag de la dernière release : aucun appel à
   `api.github.com`, donc pas de limite de 60 requêtes par heure.
2. Si ce tag (`vX.Y.Z`) est plus récent, le launcher télécharge `SHA256SUMS` et
   `SHA256SUMS.asc` de la release et vérifie la signature avec **la clé de
   release compilée dans le module** (`ReleaseKey.cs`, empreinte
   `1811 C0DE F11F C4A3 D25D  58D6 9A50 7167 8D0C 90AD`), jamais avec la clé
   jointe à la release. Vérificateur maison (`OpenPgp.cs`, `Ed25519.cs` : .NET 10
   n'a pas d'Ed25519) : signature détachée v4, EdDSA Ed25519, SHA-256 ou SHA-512.
3. La liste signée est le manifeste : la version (tirée des noms de fichiers,
   qui doit être celle du tag : une ancienne liste signée rejouée sous un
   nouveau tag est refusée), le paquet à prendre et son SHA-256.
4. Au démarrage (`auto`), la recherche n'a lieu que si l'option
   `launcherUpdateCheck` n'est pas `false` (Options › Interface), si le réseau
   est là, et si la dernière (qui n'avait rien trouvé) date de plus de 6 heures
   (`{data}/launcher-update.json`). « Rechercher maintenant » cherche toujours.
   Hors ligne ou GitHub injoignable : rien n'est signalé au démarrage.

**Installation** (`POST /api/LauncherUpdate/install`), selon la façon dont le
launcher a été installé (`LauncherUpdater.Probe`) — jamais pendant qu'un jeu
tourne :

| Installation | Reconnue par | Mise à jour |
|---|---|---|
| Windows, installateur NSIS | `uninstall.exe` à côté de l'exécutable | télécharge l'installateur dans `{data}/updates/`, vérifie son SHA-256, le lance avec `/P /UPDATE /R` (barre de progression sans question, puis redémarrage : les arguments du plugin updater de Tauri) et quitte. L'installateur réinstalle au même endroit (registre) ; il écrase ses fichiers sans toucher au reste du dossier (jeux installés à côté). |
| AppImage | `APPIMAGE` | télécharge à côté du fichier, vérifie, remplace `$APPIMAGE` (renommage), le relance sans les variables de l'ancien montage (`APPDIR`, chemins dans `/tmp/.mount_…`) et quitte. Dossier en lecture seule : lien vers la release. |
| Flatpak | `FLATPAK_ID` ou `/.flatpak-info` | pas de remplacement : la page de la release et `flatpak install --user <fichier>.flatpak` |
| `.deb` | exécutable sous `/usr/` | pas de remplacement : la page de la release et `sudo apt install ./<fichier>.deb` |
| autre (hôte de dev, dossier décompressé, macOS) | — | la page de la release |

Pourquoi pas le plugin updater de Tauri : il demande sa propre signature
(minisign) et son propre manifeste (`latest.json`), donc une deuxième clé et
une étape de plus dans les releases, du Rust dans la coquille générique de
NetVue, et il ne sait rien du Flatpak, du `.deb`, ni des jeux qui tournent. Le
côté .NET réutilise la signature GPG que les releases ont déjà.

**Contrat avec les releases** : le module ne reconnaît que ces noms dans
`SHA256SUMS` — `any360-launcher-<v>-windows-x64-setup.exe`,
`any360-launcher-<v>-linux-x86_64.AppImage`,
`any360-launcher-<v>-linux-x86_64.flatpak`, `any360-launcher_<v>_amd64.deb` —
et `SHA256SUMS.asc` doit être signé avec la clé ci-dessus
(`tools/ci/sign-release.sh`). Changer de clé : publier d'abord une release
signée avec l'ancienne qui embarque la nouvelle dans `ReleaseKey.cs`.

Interface : un avis persistant (`launcher.notices`) « Any360 Launcher x.y.z est
disponible » avec « Installer et redémarrer » (ou « Voir la version ») et « Plus
tard », la progression du téléchargement ; dans Options › Interface, l'option,
la version installée, « Rechercher maintenant » et la commande pour
Flatpak/`.deb`. Tests : `LauncherUpdateTests` (vecteurs RFC 8032, vraie
signature de la v0.3.3, listes falsifiées ou rejouées, faux GitHub de bout en
bout ; les paquets de test sont signés par une clé de test, `TestData/`) et
`launcherupdate.test.ts`.

## CI et paquets NetVue

`.github/workflows/ci.yml` : tests .NET + JS (Windows, Linux) à chaque push et
PR ; pour les tags et à la demande (Actions › CI › Run workflow), chaque édition pour Windows (NSIS),
Linux (AppImage, deb) et macOS (app, dmg), plus le contenu des dépôts Steam ;
ces fichiers restent dans l'exécution. Le workflow ne publie rien : une release ne contient que les paquets
compilés et signés sur la machine du propriétaire (« Build local » ci-dessous).

En local, les paquets NetVue viennent du flux local et de Verdaccio ; en CI,
`tools/ci/use-github-packages.mjs` bascule vers GitHub Packages (où la CI de
NetVue les publie) et Cargo prend `netvue-shell` dans le dépôt NetVue, public :
le jeton du workflow suffit. Un secret `NETVUE_PACKAGES_TOKEN` (PAT classique
`repo` + `read:packages`) prend le relais si NetVue redevient privé. Pour compiler le shell contre un NetVue local, définir
`NETVUE_ROOT` (par exemple `F:\NetVue`) avant `run-edition.ps1`.

Avant le publish, chaque projet de `app/plugins` et `app/src` est restauré pour le RID : NetVue compile les modules
d'une édition sans les restaurer, et sur un checkout neuf le publish échoue (NETSDK1004).

**Build local** (tant que GitHub Actions est désactivé sur le compte) : `tools/ci/build-local.ps1` fait sur cette
machine ce que fait le workflow, pour `win-x64` et `linux-x64` : le dernier commit (`git archive HEAD`, pas les
fichiers en cours), les tests, puis chaque édition (NSIS ; AppImage et `.deb` ; contenu du dépôt Steam), le tout dans
`dist/local/<commit>/` (journaux dans `logs/`). La partie Linux tourne dans une distribution WSL Ubuntu 22.04 par
`tools/ci/build-linux.sh` (utilisable aussi seul sur une vraie machine Ubuntu 22.04) ; la préparer une fois avec
`tools/ci/setup-linux.sh` (en root : `wsl -d Ubuntu-22.04 -u root -- bash tools/ci/setup-linux.sh <utilisateur>`).
Les paquets NetVue viennent du checkout NetVue local (`-NetVue`, `F:\NetVue` par défaut) : son flux NuGet, son
registre npm (démarré au besoin puis arrêté) et, pour Linux, sa caisse `netvue-shell`, qui doit contenir le commit
NetVue 6b7dbe1 (bibliothèque cherchée aussi dans le dossier de ressources de Tauri ; sur `release/launcher-packages` :
c4b484d) : sans lui, les contrôles de démarrage de l'AppImage et du `.deb` échouent. macOS demande un Mac.

```powershell
.\tools\ci\build-local.ps1                                   # Windows + Linux, les trois éditions, avec les tests
.\tools\ci\build-local.ps1 -Platforms linux -Editions Standalone -SkipTests
```

## Bibliothèque (module Library)

| Route | Rôle |
|---|---|
| `GET /api/Library/folders` | dossiers ajoutés, existence, jeux trouvés |
| `POST /api/Library/folders {path}` | ajoute un dossier de jeu (`any360.game.json`, jusqu'à 3 niveaux), un dossier de jeux ou un manifeste |
| `POST /api/Library/folders/remove {path}` | retire un dossier |

Jaquettes (cœur) : `cover` / `hero` du manifeste → `coverUrl` / `heroUrl` de
la vue du jeu ; une image locale est servie par `GET /api/launcher/art?id=&kind=`
(uniquement dans le dossier du manifeste, uniquement png/jpg/webp/avif/gif),
une URL distante doit être en https. Sans jaquette, l'UI dessine une couverture.

## Dossiers d'installation (cœur `GameFolders`, module Store)

Comme les bibliothèques de Steam : chaque dossier d'installation contient un bundle de titre Any360 par jeu
(`<dossier>/<id>` : `build/`, `game/`, `user_data/`, `any360.game.json`).

- **À côté du launcher** : `Any360Library` dans le dossier où il est installé (pour l'AppImage, à côté du fichier
  `.AppImage`). C'est le dossier par défaut, s'il est inscriptible. Les éditions Open et Standalone le déclarent
  (`GameFolders.UseAppFolder`). L'édition Steam ne le fait pas : la désinstallation Steam effacerait les jeux.
- **Dossier Any360** (`LauncherPaths.TitlesRoot`, `%LOCALAPPDATA%\Any360\titles`) : toujours lu. C'est le dossier par
  défaut quand celui du launcher est inutilisable (Program Files sans droits, `/usr` du .deb, hôte de développement,
  `ANY360_HOME` des tests). Il sert aussi de cache aux jaquettes du Magasin pour les jeux pas encore installés.
- **Dossiers du joueur** : ajoutés avec « Nouveau dossier… » (fenêtre système de choix de dossier,
  `FilePicker.PickFolderAsync`), enregistrés dans `install-folders.json`. Un dossier vide est pris tel quel ; sinon un
  `Any360Library` est créé dedans. Les dossiers imbriqués et les dossiers non inscriptibles sont refusés. Un dossier
  qui contient encore des jeux ne peut pas être retiré.

Un jeu est là où se trouve son bundle (`build/`, `game/` ou un manifeste ; les jaquettes seules ne comptent pas).
Télécharger un nouveau jeu ouvre la fenêtre de choix du dossier, avec le dossier par défaut présélectionné. Le dossier
choisi devient le défaut. Au premier « Activer avec le disque », la même fenêtre s'ouvre ; si le dossier choisi est
différent, le portage déjà téléchargé y est déplacé (`BundleMover` : renommage sur le même disque, sinon copie puis
suppression). Une copie interrompue laisse le bundle où il était. La bibliothèque lit tous ces dossiers. Le
désinstalleur NSIS ne supprime que ses propres fichiers, donc `Any360Library` survit à une mise à jour ou à une
désinstallation.

| Route | Rôle |
|---|---|
| `GET /api/Store/folders` | les dossiers : type (`launcher`, `any360`, `user`), défaut, espace libre, jeux installés |
| `POST /api/Store/folders/add` | fenêtre système de choix de dossier, puis ajout du dossier |
| `POST /api/Store/folders/default {path}` · `POST /api/Store/folders/remove {path}` | change le dossier par défaut · retire un dossier sans jeu |
| `POST /api/Store/install {id, folder}` · `POST /api/Store/activate {id, path, folder}` | `folder` : le dossier choisi (le défaut s'il est absent) |

## Limites connues

- Les bundles de modules reçoivent `vue` par le shim de NetVue, qui (client
  0.10) n'exporte pas `withModifiers` : pas de modificateurs d'événement
  (`@submit.prevent`…) dans les modules ; le test `module-bundles.test.ts`
  vérifie chaque bundle contre les shims.
- Les classes Tailwind d'un module sont générées dans la feuille du cœur :
  reconstruire le client après avoir changé l'interface d'un module.

- Les bundles des modules sont stylés par la feuille de l'app, qui scanne
  `plugins/` (`@source`). Un module externe (autre dépôt) devra livrer sa propre
  feuille, construite sur le thème `any360`.
- Un module qui échoue à la composition est ignoré et signalé, les autres
  démarrent (corrigé dans NetVue, commit `d33a0e0` de la PR NetVue#6).
- Les dépendances NetVue viennent du dépôt local (`nuget.config`, `.npmrc`,
  chemin du crate `netvue-shell`) tant que NetVue n'est pas publié.

## Captures d'écran (module Screenshots)

La touche F5 d'Any360 (`bind_any360_screenshot`) écrit `any360_<n>.png` dans `<données utilisateur>/screenshots`, le
dossier de données du titre (Any360 `bb1222a`) : inscriptible sur tous les systèmes, et indépendant de la façon dont le
jeu a été lancé. Le cœur trouve ce dossier de la même façon partout (`GameManifest.ResolveTitleUserData`) : le
`userData` du manifeste, sinon son argument `--user_data_root` (placeholders résolus comme au lancement), sinon le
défaut du runtime ReXGlue, `<dossier utilisateur>/<nom de l'exécutable>` — sous Windows `Documents` (ReXGlue 0.10) ou
le dossier local des applications (SDK plus récents, celui des Simpsons), le premier qui existe ; ailleurs
`$XDG_DATA_HOME`, sinon `~/.local/share`. Les manifestes du Magasin et des standalones déclarent toujours `userData`.

Le module liste ces images (`GET /api/Screenshots/list?id=`, les plus récentes d'abord) et ouvre le dossier dans le
gestionnaire de fichiers du système (`POST open`, `SystemShell.OpenFolder` : Explorer, `open`, `xdg-open`) ; les images
passent par la route du cœur `user-image`, limitée aux images du dossier de données du jeu. Sur la page du jeu, la
section « Captures d'écran » : les 8 dernières en vignettes puis « Tout voir », une visionneuse (flèches, Échap,
boutons utilisables à la manette) et, sans capture, l'indication F5. Relue quand l'état du jeu change (après une
session). Tests : `ScreenshotsTests` (.NET), `screenshots.test.ts`.

## Contenu additionnel (module Content)

Les DLC d'un jeu Xbox 360 sont des **paquets STFS** du Marketplace (type de contenu `0x00000002`), pas des disques. Le
module les gère pour tous les portages, sans code propre à un jeu : le joueur ajoute le fichier de paquet qu'il possède
(tel que la console le range : un fichier nommé par 40 chiffres hexadécimaux), le launcher l'installe là où le
gestionnaire de contenu du runtime le cherche, et le jeu ne fait que l'énumérer.

- **Lecture** (`StfsPackage`, cœur, `src/…/Content/Stfs.cs`) : en-tête LIVE / PIRS / CON (ID de titre, type, ID de
  contenu, nom affiché, masque de licence). L'ID de contenu est le SHA-1 de l'en-tête signé, qui contient le hachage
  de tête de l'arbre de hachage : il désigne un paquet exact, et le launcher vérifie l'en-tête, chaque table de hachage
  (jusqu'à trois niveaux, donc toutes les tailles) et chaque bloc avant de l'écrire. Fichiers contigus ou chaînés,
  noms dangereux refusés (`..`, `:`, noms de périphériques Windows). Les paquets lecture-écriture (sauvegardes) sont
  refusés. La signature Microsoft n'est pas vérifiée.
- **Acceptation** : seulement le contenu du Marketplace de **ce** jeu (ID de titre du manifeste). Une mise à jour de
  titre (`0x000B0000`), une sauvegarde ou le paquet d'un autre jeu sont refusés avant toute copie, avec la raison.
- **Emplacement** : la disposition de la console et du runtime de référence, que le XAM d'Any360 suit
  (`marketplace_root`, Any360 0.1.855 et suivantes) :

  ```
  <données du titre>/0000000000000000/<ID DE TITRE>/00000002/<ID DE CONTENU>/…                 fichiers du paquet
  <données du titre>/0000000000000000/<ID DE TITRE>/Headers/00000002/<ID DE CONTENU>.header    fiche du contenu
  ```

  Le contenu du Marketplace appartient à la console, pas à un profil : le dossier du XUID nul, à côté des dossiers des
  profils (les sauvegardes) et jamais dedans. Le `.header` est le `XCONTENT_AGGREGATE_DATA` que le gestionnaire
  énumère (périphérique, type, nom affiché, nom de fichier, ID de titre), suivi du masque de licence du paquet
  (4 octets, petit-boutiste) que le jeu reçoit en ouvrant le paquet. `<données du titre>` est le dossier que
  `GameManifest.ResolveTitleUserData` trouve (comme pour les captures d'écran).
- **Installation** (tâche de fond, `JobRegistry`, annulable) : extraction dans `.install-<id>` à côté du dossier du
  type, puis déplacement en bloc, l'en-tête en dernier. Le pack est absent, l'ancienne copie ou complet ; un échec ou
  une annulation laisse la copie installée telle quelle. Espace libre vérifié avant (taille + 64 Mo). Aucun lien
  (jonction) n'est suivi entre le dossier de données et les packs.
- **Retrait** : seulement un pack installé (dossier nommé par l'ID de contenu et en-tête qui nomme ce titre), sorti du
  dossier du type d'un seul renommage puis supprimé ; rien d'autre n'est touché. Ni l'installation ni le retrait
  pendant que le jeu tourne.
- **Sauvegardes** : le module Saves n'archive, ne hache, ne synchronise ni ne restaure jamais le dossier
  `0000000000000000` (ni `screenshots`) quand le dossier de sauvegarde est celui des données du titre
  (`SaveArchive.NotSaves`) ; une restauration ne remplace que les sauvegardes.
- **Catalogue** (`dlc`, optionnel, copié dans le manifeste par le Store ; un manifeste déjà installé est réécrit quand
  la liste change ; `package_standalone.py` le copie aussi) :

  ```json
  "dlc": [ { "contentId": "E4DDBC100F97B6954B84E82ED807E79B5A4314C0", "name": "Four-Play Pack" },
           { "contentId": "AA10729E62721B4EAF674486684E31CD9B94AC4F", "name": "Free-For-All Pack", "requiresTitleUpdate": true } ]
  ```

  Il donne le nom des packs connus (la page les liste même non installés) et ceux que le portage ne peut pas utiliser :
  `requiresTitleUpdate` = le pack ne marche qu'avec une mise à jour du titre (son code est dans la mise à jour) que ce
  portage n'exécute pas ; il est refusé. Un paquet du Marketplace absent de la liste s'installe quand même, avec son
  nom affiché.
- **Mises à jour de titre** : pas encore. Une mise à jour (`Default.xexp`) remplace du code du jeu ; un portage doit
  être recompilé avec ce code et choisir au démarrage quel code exécuter. Aucun portage publié ne le fait, donc le
  launcher refuse les paquets de mise à jour au lieu de les installer pour rien. Quand un portage en aura une, le
  catalogue la décrira (hachage du `.xexp`, build séparé ou non) et ce module l'installera de la même façon.

| Route | Rôle |
|---|---|
| `GET /api/Content/list?id=` | packs installés et connus, raison quand le jeu ne peut pas en recevoir, jeu lancé ? |
| `POST /api/Content/pick` | fenêtre système de choix de fichier |
| `POST /api/Content/install {id, path}` | vérifie l'en-tête, puis installe en tâche de fond |
| `GET /api/Content/job?id=` · `POST /api/Content/cancel {id}` | progression · annulation |
| `POST /api/Content/remove {id, contentId}` | retire un pack |

Sur la page du jeu, la section « Contenu téléchargeable » (après les captures d'écran) : les packs, leur taille, « Non
installé » ou « Demande une mise à jour du titre… » pour les packs connus, « Ajouter depuis un fichier… », la
progression, et Retirer après confirmation. Cachée pour un jeu sans dossier de données ni ID de titre (sauf s'il a des
packs connus : elle dit alors pourquoi). Tests : `ContentTests` (.NET : lecteur STFS, installation, refus, retrait,
sauvegardes, catalogue), `content.test.ts` ; côté Any360, `sys_adapter_tests` (`MarketplaceContentAdapters`).

## Contrôles (module Controls)

Options › Contrôles, globales ou par jeu (« Global » / « Personnalisé », retour au global) ; en Big Picture la même
page en plein écran (`/bigpicture/controls`). La page montre la manette Xbox 360 que lit le titre (dessin original),
ses 16 contrôles en deux colonnes (gâchettes, boutons, Back / Start, clics des sticks, croix, A B X Y) et, comme la
configuration de manette de Steam, une ligne de l'entrée sélectionnée vers sa place sur le dessin. Chaque entrée montre
le bouton de la manette du joueur qui la fait, avec les glyphes d'Any360 (`tools/sync-glyphs.mjs <checkout Any360>`
copie `assets/glyphs` : Xbox 360, Xbox, PS3/4/5, Switch, Steam Controller, Steam Deck).

- **Manettes** : l'API Gamepad du navigateur, toutes les manettes ; la famille vient de l'id (vendeur / produit) ;
  le joueur n est la n-ième manette (Any360 donne aussi la plus petite place libre). Chaque manette navigue (croix,
  stick gauche), choisit avec son bouton de validation (A Xbox, croix PlayStation, A Switch), revient avec B (rond),
  valide avec Start. Sans manette (WebKitGTK sans gamepad), la souris et le clavier suffisent : le bouton se choisit
  dans une liste.
- **Choisir un bouton** : sur la manette qui a choisi l'entrée (son appui de validation ne compte pas, le suivant
  oui), ou n'importe laquelle quand l'entrée a été choisie à la souris ; Échap ou 6 s annulent.
- **Doublons** : deux contrôles sur le même bouton sont en rouge (entrées et dessin) ; « Valider » attend que chacun
  ait le sien, sur tous les onglets.
- **Écran partagé** : un onglet « Tous les joueurs » (profil `gamepad`) et un par joueur, chacun avec son numéro et
  sa couleur (bleu, rouge, vert, rose, l'ordre des lumières des manettes) sur l'onglet, l'entrée sélectionnée, la ligne
  et l'anneau de lumière autour du bouton Guide du dessin. Changer un contrôle sur l'onglet d'un joueur lui donne sa
  disposition (profil `player<n>`, base `gamepad`, Any360 `52e6916`). La page s'ouvre sur le joueur de la première
  manette utilisée, puis LB / RB (ou un clic) changent de joueur ; la manette du joueur affiché vibre brièvement pour
  qu'il la reconnaisse (les manettes qui savent afficher un numéro ou une couleur le feront en jeu, par SDL).
- **Big Picture** : la fenêtre d'options passe en plein écran avec la barre du bas (◀ ▶ changent une glissière ou
  une liste, `adjust` de `useSpatialNav`), et Contrôles s'y ouvre en plein écran depuis sa ligne (B y revient), des cartes de joueurs (numéro, couleur, manette, disposition commune ou la sienne)
  et la barre du bas de Big Picture : LB/RB Joueur, A Choisir, Y Par défaut, X Annuler, B Retour, Start Valider
  (chaque indication est aussi un bouton à la souris).
- **Clavier et souris** : ils rejoignent un joueur comme une nouvelle manette (« Rejoindre avec le clavier et la
  souris » sur la page du joueur, pris à un autre joueur s'il les avait ; « Retirer le clavier »), option
  `keyboardPlayer` passée en `--any360_keyboard_player` (Any360 `dcf106f`). La carte du joueur l'indique (« Xbox +
  clavier ») et sa page bascule entre Manette et Clavier et souris : la souris sur le stick droit (et sa sensibilité),
  et une touche ou un bouton de souris (gauche, droit, molette : ceux que le pilote du runtime lit) par contrôle, les
  16 de la manette et les quatre directions de chaque stick. La touche se choisit en l'appuyant (`event.code` : la
  même place en AZERTY et en QWERTY ; Échap annule), le bouton de souris en cliquant dans le cadre prévu. Disposition
  par défaut d'un jeu PC (ZQSD/WASD par place, la souris, gâchettes sur les clics), écrite en entier dans le profil
  `keyboard_mouse` qu'Any360 remet au pilote clavier du runtime (`keybind_*`, `mnk_mouse`).
- **Stockage** : l'option `inputBindings`, le fichier de bindings d'Any360 (docs/GLYPHS.md section 2) en texte ; les
  entrées que la page n'édite pas (sticks, clavier/souris) sont gardées. Au lancement, le module l'écrit dans
  `<données du launcher>/bindings/<id>.json` et passe `--any360_input_bindings=<fichier>` (rien sans disposition).

Tests : `ControlsTests` (.NET), `controls.test.ts`.

## Langues

Le launcher existe en anglais, français, espagnol, allemand, portugais, chinois simplifié et traditionnel, japonais,
coréen et russe ; anglais par défaut.

- **Qui décide** : le cœur (`Localization.cs`). L'option globale `language` (Options › Interface › Langue), sinon la
  langue du système (culture d'interface, puis `LANGUAGE` / `LC_ALL` / `LANG` sous Linux), sinon l'anglais. Le chinois
  suit l'écriture ou la région (traditionnel pour Taïwan, Hong Kong, Macao), tout portugais donne `pt`. Le client
  affiche ce que dit `/api/launcher/environment` (`locale`, `systemLocale`) : la page et les messages du serveur sont
  toujours dans la même langue.
- **Client** : un petit moteur dans le design system (`design-system/src/i18n.ts`, partagé par `@any360/ui`) :
  `registerMessages(espace, catalogues)`, `t('espace.clé', { paramètres })` réactif, pluriels par `Intl.PluralRules`,
  dates, durées relatives, nombres et temps de jeu dans la langue courante. Chaque partie a `src/locales/<langue>.json`
  et un `src/i18n.ts` qui les enregistre tous (`catalogsFrom(import.meta.glob(...))`) ; une clé absente d'une langue
  retombe sur l'anglais. Espaces : `ui` (design system), `launcher` (cœur), puis un par module (`store`, `controls`…).
- **Serveur** : les messages renvoyés au client (erreurs, étapes des tâches, état de synchronisation) viennent de
  `Locales/<langue>.json` incorporés à chaque assemblage (`Texts`, `CoreText`) : le cœur, Library, Saves, Screenshots,
  Store.
- **Ajouter une langue** : son code dans `LOCALES` (client) et `Localization.Languages` (serveur), puis un fichier par
  dossier `locales` / `Locales`. **Ajouter un texte** : une clé dans `en.json` et dans chaque langue.
- **Tests** : `tools/i18n.test.ts` (chaque catalogue client dans chaque langue : clés, paramètres, pluriels),
  `LocalizationTests` (catalogues .NET, choix de la langue) ; les tests existants tournent en français
  (`tools/vitest.setup.ts`, `TestCulture.cs`) et chaque module a un test en anglais.

