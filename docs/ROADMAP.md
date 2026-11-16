# Any360Launcher — Roadmap

Un launcher open source et multiplateforme pour les jeux portés avec **Any360** :
une bibliothèque façon Steam, une page par jeu, un mode bureau et un mode
**Big Picture** à la manette, et des sauvegardes qui suivent le joueur —
**sans aucune infrastructure à nous**. Tout s'appuie sur ce qui existe déjà :
GitHub pour les jeux et leurs mises à jour, Steam / Google Play Games / Apple
pour le cloud, les stores pour la distribution.

## Principes

1. **Zéro infra.** Pas de serveur, pas de compte Any360. Un catalogue = un dépôt
   GitHub ; une mise à jour = une release GitHub ; un cloud = celui de la
   plateforme qui a lancé le launcher.
2. **Le launcher ne distribue aucun contenu de jeu.** Il installe des builds
   Any360 publiés par leurs dépôts ; les données du jeu original viennent de
   l'utilisateur, qui doit les posséder.
3. **On ne réinvente pas la roue.** Interface calquée sur les usages de Steam
   (bibliothèque, page de jeu, Big Picture) ; composants daisyUI ; NetVue pour
   l'app ; Tauri pour la distribution.
4. **Une base, deux modes.** Bureau (souris/clavier) et Big Picture (manette,
   TV, Steam Deck) partagent les mêmes données et composants ; seul le gabarit
   change.
5. **Local d'abord.** Tout marche hors ligne ; le cloud est une couche en plus.

## Architecture (cible)

```
┌─ Tauri shell (netvue-shell, Rust) ── fenêtre, netvue://, manette native (SDL) ─┐
│  Vue 3 + Tailwind + daisyUI (@any360/ui)  ── Bureau | Big Picture              │
│        │ fetch /api/…                                                          │
│  NetVue.Engine (.NET NativeAOT) — modules :                                    │
│    Library · Launcher · Playtime · Achievements · GitHub · Settings(Any360)    │
│    Saves: Local | SteamCloud | PlayGames | GameCenter   (un module par plateforme)│
└────────────────────────────────────────────────────────────────────────────────┘
        │ lance                                  │ lit / écrit
   jeux Any360 (process natif)            config & saves Any360 du jeu
```

Chaque capacité est un **module NetVue** : la composition statique (NativeAOT)
choisit par plateforme quels modules sont compilés (pas de Steam sur iOS, pas de
Game Center sur Windows…), sans `if` dans le code.

## Phases

### Phase 0 — Fondations *(en cours)*
- [x] NetVue sur Tauri + NativeAOT (PR NetVue#6)
- [x] Design system `@any360/ui` : thème daisyUI `any360`, composants, vitrine
- [ ] Logos Any360 / Any360Launcher (session séparée, `brand/`)
- [ ] Dépôt GitHub, CI (build Windows/Linux, tests), licence
- [x] Squelette d'app découpé en cœur + modules + éditions ([ARCHITECTURE.md](ARCHITECTURE.md))

### Phase 1 — Bibliothèque locale *(MVP Windows + Linux — en cours : manifestes, lancement avec options, temps de jeu, historique GitHub, ajout de jeu depuis l'UI, jaquettes faits, tests automatisés .NET + JS ; reste sélecteur de dossier natif, filtres/tri/favoris, état crash + journal, Linux)*
- Ajouter un jeu : dossier d'installation ou build téléchargée → lecture de son
  **manifeste Any360** (`any360.game.json` : id, titre, exécutable par OS,
  version Any360, dépôt GitHub, images).
- Grille de vignettes + liste latérale, **recherche par nom**, filtres
  (installé, récent, favoris), tri.
- **Lancement** : process natif avec les arguments Any360, suivi de l'état
  (en cours / quitté / crash), journal de lancement.
- **Temps de jeu** : mesuré par le launcher (début/fin de process), stocké
  localement, « dernière session », total.
- Page de jeu : hero, bouton Jouer, temps de jeu, succès, mises à jour.

### Phase 2 — Big Picture et manette *(en cours : départ sur la carte centrale, carte sélectionnée entourée / agrandie / en surbrillance, navigation de carte en carte, réglages globaux (Start) et du jeu (X), B ferme la fenêtre puis quitte, fenêtres navigables au pad, tenu en 1280×800 ; reste réglages manipulables au pad (curseurs, listes), recherche + clavier virtuel, entrée manette native)*
- Gabarit Big Picture : rangées horizontales, focus visible, tout au pad.
- Navigation spatiale (flèches / D-pad / stick), A = valider, B = retour,
  Y = recherche, Menu = réglages ; clavier virtuel pour la recherche.
- Entrée manette **native** côté shell (SDL ou Steam Input) relayée à
  l'interface — WebKitGTK (Steam Deck) n'a pas de Gamepad API fiable.
- Steam Deck : démarrage en mode Jeu, résolution 1280×800, lisibilité à 1 m.

### Phase 3 — Réglages Any360
- Éditeur des paramètres **exposés par Any360** à partir de leur schéma :
  vidéo (résolution, échelle, MSAA, limite d'images, VSync), audio,
  **contrôles** (remappage manette et clavier, profils), options par jeu.
- Valeurs globales + surcharge par jeu, réinitialisation, aperçu des touches.

### Phase 4 — GitHub : mises à jour et succès
- Historique des mises à jour d'un jeu = **releases** de son dépôt
  (version, date, notes) ; détection d'une nouvelle build, téléchargement,
  installation, retour arrière.
- **Succès** : définitions publiées par le dépôt du jeu
  (`achievements.json` : id, nom, description, icône), déverrouillages
  rapportés par le runtime Any360 ; progression par jeu et globale.
- Cache local + requêtes anonymes GitHub (limites de débit à gérer), jeton
  optionnel.

### Phase 5 — Sauvegardes *(en cours : instantanés, synchro à trois voies par dossier — Steam Auto-Cloud pour l'édition Steam — et restauration faits ; reste Google Play Saved Games et Game Center/iCloud avec les éditions mobiles)*
- **Local par défaut** (disque ou périphérique), un dossier par jeu,
  instantanés avant chaque lancement.
- Abstraction `SaveProvider` : `Local`, `SteamCloud`, `PlayGamesSavedGames`,
  `GameCenterSavedGames`, choisi selon la plateforme et le mode.
- **Méta-save** : le launcher est « le jeu » pour la plateforme ; sa sauvegarde
  est un **agrégat** (archive + manifeste : jeu, version, horodatage,
  empreinte) de toutes les saves des jeux Any360. Synchronisation par jeu,
  résolution de conflits (plus récent / choix utilisateur / conserver les deux).
- Limites à respecter : quotas Steam Cloud par app, taille des Saved Games
  Google, iCloud/Game Center côté Apple.

### Phase 6 — Distribution *(en cours : CI GitHub — tests, installeurs Windows NSIS, Linux AppImage/deb, macOS app/dmg, contenu des dépôts Steam, releases sur tag ; édition Steam et kit steamcmd ; reste signature, winget, Flatpak, Android, iOS)*
| Cible | Canal | Point d'attention |
|---|---|---|
| Windows | Installeur NSIS (Tauri), winget | WebView2 installé par l'installeur |
| Linux / Steam Deck | AppImage / Flatpak | WebKitGTK, mode Jeu |
| Steam | App Steamworks (le launcher comme « jeu ») | App ID payant, validation Valve, Steam Cloud = méta-save |
| Android | Google Play / APK | NativeAOT Android, Play Games Services |
| iOS | App Store / TestFlight | Pas de code exécutable téléchargé : jeux embarqués ou sideload ; Game Center |

- **Standalone par portage** *(fait)* : chaque release d'un portage a aussi
  `…-windows-x64-standalone.zip` — le launcher réduit à ce jeu (Activer avec le
  disque, Jouer, réglages, succès, temps de jeu), portable (dossier déplaçable).

### Phase 7 — Store *(en cours : catalogue GaetanVigner/Any360Catalog, téléchargement des releases, activation par le disque — dans le cœur, partagée avec l'édition Standalone —, jaquettes ; reste fenêtre de fichier et vraie ISO testées par l'utilisateur, mises à jour)*
- **Catalogue = un dépôt GitHub** (`any360-catalog`) : une entrée JSON par jeu
  porté (dépôt, images, plateformes, compatibilité, état), validée par CI.
- Le launcher lit l'index (raw GitHub / Pages), affiche le store, installe
  depuis les releases du dépôt du jeu. Contribuer = ouvrir une PR.

## Questions ouvertes
- Format exact du manifeste de jeu et du schéma de réglages : à définir **dans
  Any360** (le launcher les consomme, ne les invente pas).
- Comment le runtime rapporte succès et temps de jeu (fichier, pipe, IPC) ?
- Steam : app gratuite autorisée pour un launcher de jeux recompilés ? À
  vérifier avec Valve avant d'investir dans la Phase 5 Steam Cloud.
- iOS : jeux embarqués dans l'app vs sideload (AltStore) — décision produit.
