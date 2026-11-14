# Any360 Launcher — code

Découpage, contrats et éditions : [`../docs/ARCHITECTURE.md`](../docs/ARCHITECTURE.md).

```bash
# Interface (cœur) + bundles des modules — workspace npm à la racine du dépôt
npm install                                  # (racine ; registre NetVue local, cf. .npmrc)
npm run build --workspace=app/Any360Launcher.Client
npm run build --workspaces --if-present      # inclut les modules (plugins/*/client)

# Développement : hôte Photino, modules chargés à chaud depuis plugins/, API en HTTP sur :8000
dotnet run --project Any360Launcher.App

# Édition (NativeAOT + Tauri)
dotnet publish editions/Open -c Release -r win-x64 -o publish/Open
cargo build --release --manifest-path editions/Open/shell/Cargo.toml
```

Les jeux viennent de manifestes JSON : `games/` à côté de l'app (cœur) et,
avec le module Library, `%APPDATA%\Any360Launcher\library`, les dossiers
ajoutés depuis « Ajouter un jeu » (chacun contenant un `any360.game.json`,
enregistrés dans `library.json`) et `ANY360_LIBRARY`. Un manifeste peut
donner ses jaquettes (`cover`, `hero`) : images à côté de lui ou URL https.
Les jeux Any360 ont un dossier standard par titre, à ajouter une fois :
`%LOCALAPPDATA%\Any360	itles` (format et outil de jaquettes : `docs/TITLE_BUNDLE.md`
d'Any360).

## Tests

```bash
# .NET : cœur et modules (manifestes, options, lancement, routes, bibliothèque, jaquettes…)
dotnet test tests/Any360Launcher.Tests

# JS (racine du dépôt) : design system, client du cœur, clients des modules,
# et compatibilité des bundles de modules avec les shims de l'hôte
npm test
```

Chaque fonction a ses tests ; les tests .NET écrivent dans un dossier de
données temporaire (`ANY360_LAUNCHER_DATA`), jamais dans `%APPDATA%`.
