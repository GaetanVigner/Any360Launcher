# @any360/ui — design system d'Any360Launcher

Vue 3 + **Tailwind CSS 4 + daisyUI 5**, thème unique `any360`, inspiré de
Steam (bibliothèque, page de jeu, Big Picture). Objectif : une interface
**uniforme**, construite avec les classes de daisyUI plutôt qu'avec du CSS
écrit à la main.

```bash
npm install
npm run dev      # vitrine sur http://localhost:5180
npm run build    # vue-tsc + build de la vitrine
```

## Les règles

1. **Une seule source de style : [`src/styles/any360.css`](src/styles/any360.css).**
   Couleurs, rayons, tailles, police : tout est dans le thème daisyUI `any360`.
   Pour changer l'apparence, on change le thème — jamais un composant.
2. **Les classes daisyUI d'abord.** `btn`, `card`, `menu`, `tabs`, `navbar`,
   `input`, `select`, `toggle`, `range`, `badge`, `progress`, `stat`, `list`,
   `timeline`, `table`, `kbd`, `alert`, `fieldset`, `carousel`… Leurs
   modificateurs (`btn-accent`, `badge-soft`, `menu-active`…) avant toute
   classe Tailwind.
3. **Tailwind seulement pour la mise en page** (flex, grid, gap, padding,
   tailles, `aspect-*`) et pour les couleurs **du thème** (`bg-base-200`,
   `text-base-content/60`, `ring-primary`). Jamais de couleur en dur
   (`#…`, `text-blue-500`).
4. **Pas de `<style>` dans les composants**, pas d'attribut `style`. Seules
   exceptions, parce qu'elles sont des données et non du style : les teintes
   des jaquettes générées (attributs SVG) et la variable `--value` de
   `radial-progress`, qui est l'API de daisyUI.
5. **Un composant maison seulement si daisyUI n'a pas d'équivalent**
   (vignette de jeu, rangée Big Picture, ligne de succès…), et il est
   lui-même un assemblage de classes daisyUI.
6. **Icônes : Lucide**, en SVG, jamais d'emoji. Taille via `size-*`.
7. **Navigable à la manette.** Tout élément actionnable reçoit `data-nav` ;
   le focus est toujours visible (`ring-accent`, le cyan), les animations respectent
   `motion-reduce`.

## Couleurs (thème `any360`)

| Rôle | Valeur | Usage |
|---|---|---|
| `base-300` | `#0e131b` | barre de titre, pied Big Picture |
| `base-200` | `#141a24` | barres latérales, panneaux |
| `base-100` | `#1a2230` | fond de page |
| `base-content` | `#c9d4e0` | texte (contraste ≈ 11:1 sur `base-100`) |
| `primary` | `#8b7bff` (Prism violet) | **Jouer**, Installer, onglet actif, progression |
| `accent` | `#5ed6ea` (Flux cyan) | **anneau de focus** (manette, clavier), 10:1 sur le fond |
| `secondary` | `#2c3b52` | boutons secondaires |
| `warning` | `#ffa24c` (Ember) | succès débloqués, alertes |
| `info / success / error` | | statuts (`success` = « En cours ») |

Polices : **Inter** pour l'interface, **Sora** (`font-display`, la famille du
logo) pour les grands titres et le Big Picture ; auto-hébergées, l'app
fonctionne hors ligne. Palette et polices : [`brand/README.md`](../brand/README.md). Rayons volontairement petits, comme Steam.

## Deux modes, une base

Le mode **Big Picture** agrandit toute l'interface en passant la taille de
police racine à 20 px (`text-[20px]` sur `<html>`) : toutes les tailles
daisyUI et Tailwind étant en `rem`, rien d'autre ne change. Le gabarit diffère
(rangées horizontales, barre d'aide des boutons), pas les composants.

- `useSpatialNav(root)` — couches et lignes, comme un menu de jeu (flèches, D-pad) :
  haut/bas = ligne suivante, gauche/droite = dans la ligne ou la valeur du réglage,
  A entre dans une couche, Échap/B en sort (voir `docs/ARCHITECTURE.md`).
- `useGamepad(handlers)` — lit la manette (Gamepad API) : D-pad/stick avec
  répétition, A valider, B retour, Y rechercher, Start menu. Sur Steam Deck
  (WebKitGTK), l'entrée manette passera par la coquille native (cf. roadmap).

## Composants

| Composant | Rôle | Bâti sur |
|---|---|---|
| `AppNavbar` | barre de titre bureau | `navbar`, `tabs-border`, `btn`, `indicator`, `status` |
| `LibrarySidebar` | liste des jeux + recherche | `input`, `menu`, `mask` |
| `GameCapsule` | vignette de jeu | `badge`, ring du thème |
| `GameShelf` | rangée horizontale | `carousel` |
| `GameHero` | haut de page de jeu | `btn-accent`, `stats`, `progress` |
| `AchievementList` | succès | `list`, `progress` |
| `UpdateTimeline` | releases GitHub | `timeline` |
| `KeyBindingTable` | remappage | `table`, `kbd` |
| `SaveProviderList` | stockage des saves | `fieldset`, `radio`, `badge` |
| `OptionRow` | une option ; en portée *jeu*, « Global » / « Personnalisé » + retour au global | `badge-soft`, `btn-ghost` |
| `ButtonGlyph` / `ButtonHints` | aides de boutons | `kbd` |
| `GameCover` | jaquette réelle ou générée | `img` / SVG |

## Options et surcharges par jeu

Pas de page « Réglages » séparée : comme dans Steam, un **engrenage** ouvre
une fenêtre d'options (`modal` daisyUI, catégories à gauche).

- depuis la **barre de titre** : options globales (Vidéo, Contrôles,
  Sauvegardes, Interface) ;
- depuis la **page d'un jeu** : les mêmes options surchargeables (Vidéo,
  Contrôles) plus celles propres au jeu (Lancement : version d'Any360,
  arguments). Chaque ligne dit « Global » ou « Personnalisé » avec un retour au
  global ; la valeur effective est `surcharge ?? global`.

## Vitrine

`showcase/` présente les vrais écrans sur des données d'exemple, navigués
comme le launcher : Bibliothèque → page de jeu → engrenage. `#theme` affiche
la galerie du thème (primitives daisyUI habillées) — page de développement à
regarder après toute modification du thème.

## Sources

Choix guidés par le skill *ui-ux-pro-max* (contraste, focus visible, cibles
≥ 44 px, `prefers-reduced-motion`, chargement paresseux des images, pas
d'emoji). Sa proposition automatique pour « gaming » (violet néon, 3D
hyperréaliste) a été écartée : performances notées « faibles » et contraire à
la consigne « s'inspirer de Steam ».
