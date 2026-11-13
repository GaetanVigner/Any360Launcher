# Any360 brand

Logos and icons for **Any360** (the open-source toolkit/runtime that recompiles Xbox 360 games to native PC, Linux, Android and iOS builds) and **Any360 Launcher** (its game library app).

Open [`preview.html`](preview.html) to see every variant on dark and light backgrounds, the directions that were explored, and the mark in the launcher UI. Serve the folder locally first (`python -m http.server` from `brand/`) so the relative image paths load.

> Every SVG and PNG in `any360/` and `any360-launcher/` is **generated** by [`tools/build.mjs`](tools/build.mjs).
> To change the geometry or the colours, edit that file and run:
>
> ```bash
> cd brand/tools && npm install && npm run build
> ```

---

## 1. Concept: the Orbe

The mark is a sphere that shades from lime green to blue, with a capital **A** (for *Any*) cut out of it.

- **A nod, not a copy.** The green-to-blue sphere recalls the 360 era of the games Any360 brings back. The letter is an **A**, not an X, and it stays **inside** the sphere: its apex leaves a sliver of sphere above it and nothing breaks out of the outline. There is no ring or chrome bevel, and the green is not Xbox green.
- **Green to blue.** The green is where the games come from; the blue is where they go (any platform). The wordmark sets "360" in blue, not green, so the name doesn't double down on the green.
- **Launcher = Orbe + play.** The launcher mark is the same sphere with a play button cut out under the A's crossbar. The two marks are one family, and the play button means "the app that runs the games".

Exploration history (static sketches in `directions/`, shown in section 1 of the preview):

| Round | Direction | Result |
|---|---|---|
| 1 | A · Prism (isometric block, violet/cyan) | Judged too generic. |
| 1 | B · Apex, C · Orbit | Dropped. |
| 2 | **D1 · Orbe** (sphere cut by an A) | ✅ **Chosen.** The most nostalgic, and the strongest at 16 px. |
| 2 | D2 · Anneau (A inside a 4-quadrant ring) | Kept as a possible focus animation, not as the logo. |
| 2 | D3 · Lames (an X trimmed into an A) | Too thin at small sizes. |

### Trademark caution: read this

Any360 is independent and **not affiliated with, endorsed or sponsored by Microsoft or Valve**. This direction was chosen deliberately as a *nod* to the Xbox 360 era. That makes it the riskiest option: Microsoft protects the Xbox sphere trade dress, and emulation-adjacent projects attract complaints such as GitHub DMCA notices and store rejections. To stay on the right side of the line, **never**:

- use Xbox green `#107C10` (or the 2005-era chrome lime gradients), a silver/chrome ring around the sphere, or glossy 3D bevels;
- turn the A into an X, or let the cut break out of the sphere the way the Xbox X does;
- write "360" in the Xbox 360 wordmark style, or put "Xbox" in any product name, icon or store title;
- place the mark next to Xbox logos or console imagery in a way that suggests a partnership.

Always add this line wherever the logo appears publicly (README, website, store pages): *"Any360 is an independent open-source project, not affiliated with Microsoft. Xbox and Xbox 360 are trademarks of Microsoft Corporation."*
If the project ever gets a takedown, round-1 direction A (Prism) is a ready, risk-free fallback.

---

## 2. Files

```
brand/
├─ any360/                         project logo
│  ├─ any360-lockup-{color,color-on-light,mono-light,mono-dark}.svg
│  ├─ any360-symbol-{color,color-on-light,mono-light,mono-dark}.svg
│  └─ any360-avatar.svg / any360-avatar-512.png   (GitHub org / social avatar)
├─ any360-launcher/                launcher logo (Orbe + play)
│  ├─ any360-launcher-lockup-{…}.svg
│  ├─ any360-launcher-symbol-{…}.svg
│  └─ icon/                        app icon set → copy into src-tauri/icons/
│     ├─ icon.svg          master app icon (1024 grid, with glow)
│     ├─ icon-small.svg    small cut for ≤ 48 px (bigger sphere, fatter cuts, no glow)
│     ├─ favicon.svg       square favicon (= small cut)
│     ├─ icon-1024.png  icon.png (512)  256x256.png  128x128@2x.png  128x128.png  32x32.png
│     └─ icon.ico          16/24/32/48/64/128/256, PNG-compressed; ≤ 48 px use the small cut
├─ directions/                     exploration sketches (round 1 + round 2)
├─ directions-v2.html              round-2 comparison page
├─ tools/                          generator (Node, Sora font, resvg)
└─ preview.html
```

| Variant | Use it on |
|---|---|
| `color` | Dark backgrounds, the default (light text, "360" in `#1F8FE5`). |
| `color-on-light` | White or light-grey backgrounds (ink text, "360" in `#0D5BB5`). The sphere itself is the same. |
| `mono-light` | White on dark photos, key art or one-colour dark contexts. |
| `mono-dark` | Ink `#141A24` on light: print, docs, single-colour stamps. |

SVG ids are prefixed per file (`any360-s-color-…`), so several logos can be inlined in one HTML page without clashing.

**Tauri:** `tauri.conf.json → bundle.icon` expects `icons/32x32.png`, `icons/128x128.png`, `icons/128x128@2x.png`, `icons/icon.icns`, `icons/icon.ico`. The macOS/iOS `.icns` and the Android/iOS sets are not hand-made here. Generate them from the master:

```bash
npx tauri icon brand/any360-launcher/icon/icon-1024.png
```

Then **replace** the generated ≤ 48 px PNGs and `icon.ico` with the ones in this folder (small cut, sharper at those sizes).

---

## 3. Clear space and minimum size

- **Unit `x`** = ¼ of the sphere's diameter.
- **Clear space:** keep at least **1 x** empty on every side. In a square tile, the sphere takes up at most 70 % of the tile's width (86 % for the small cut).
- **Minimum size:**
  - Symbol: **16 px** (favicon). Below 48 px, use the small cut (`icon-small.svg`).
  - Lockup `Any360`: **96 px wide** on screen, 20 mm in print.
  - Lockup `Any360 Launcher`: **160 px wide**. Below that, use the symbol alone.
- The colour sphere needs a dark or white background. On green or blue mid-tones, use a mono version.

---

## 4. Palette

Recommended values for the daisyUI **`any360`** dark theme. They keep the blue-grey surfaces already chosen.

| Role | Token (daisyUI) | Hex | Notes |
|---|---|---|---|
| **Primary: Lime** | `primary` | **`#6BBE2D`** | "Play" and main action buttons, progress, the active tab. 7.6:1 on `#141A24`. |
| Primary hover / pressed | — | `#7FD03F` / `#57A022` | |
| Text on primary | `primary-content` | `#0B1A05` | ~8:1. Don't use white text on lime (2.3:1). |
| **Accent: Sky** | `accent` | **`#4FB0FF`** | **Gamepad / Big Picture focus ring**, selection, links. 7.5:1 on `#141A24`, so it reads on a TV. |
| Text on accent | `accent-content` | `#04192B` | |
| Brand blue | `secondary` | `#1F8FE5` | "360" in the wordmark, secondary buttons. Use `secondary-content` `#04192B` (white is only 3.4:1). |
| Blue deep | — | `#0D5BB5` | Sphere shadow; blue text on white (6.5:1). |
| Green on light | — | `#2F7D16` | Green text or links on white (4.6:1). |
| Ember (highlight) | `warning` | `#FFA24C` | Achievement unlocks, "new update" badges. |
| Base 300 / 100 / 200 | `base-300/100/200` | `#0F141C` / `#141A24` / `#1A2230` | `#141A24` doubles as the brand **ink**. |
| Border | — | `#243044` | |
| Base content | `base-content` | `#C9D4E0` | The wordmark text uses `#E6EDF5`. |
| Muted text | — | `#8A9AB0` | "Launcher" in the dark lockup. |

```js
// daisyUI theme sketch
any360: {
  "primary": "#6BBE2D", "primary-content": "#0B1A05",
  "secondary": "#1F8FE5", "secondary-content": "#04192B",
  "accent": "#4FB0FF", "accent-content": "#04192B",
  "neutral": "#243044", "neutral-content": "#C9D4E0",
  "base-100": "#141A24", "base-200": "#1A2230", "base-300": "#0F141C", "base-content": "#C9D4E0",
  "warning": "#FFA24C",
}
```

**Why lime primary + sky accent?** The green "Play" button carries the brand and reads instantly. Keeping focus/selection in sky blue means a gamepad user can always tell "where am I" (blue ring) apart from "what will happen" (green button). Both pass AA with large margins on the blue-grey surfaces. The provisional `#3FA9F5` is close to the new accent, so the swap in the UI is small.

---

## 5. Typography

- **Wordmark:** **Sora** Bold (700), outlined in the SVGs. "Launcher" is set in Sora Regular (400). Tracking is −1 %. "360" is in brand blue; "Any" is in ink or light text.
- **UI suggestion:** **Inter** for the launcher UI, with **Sora 600/700** for big headings and Big Picture titles. Both are SIL OFL, on Google Fonts and Fontsource, and cover Latin Extended (French accents included).
- Numbers in stats (playtime, achievements): Inter with `font-variant-numeric: tabular-nums`.

---

## 6. Do / don't

**Do**
- ✅ Use `color` on the launcher's dark surfaces and `color-on-light` on white.
- ✅ Use the symbol alone for small, focusable tiles, the taskbar and favicons. Use the small cut at 48 px and below.
- ✅ Keep 1 x of clear space. Scale proportionally.
- ✅ Use mono versions on photos and key art.
- ✅ Add the "not affiliated with Microsoft" line wherever the logo appears publicly.

**Don't**
- ❌ Use Xbox green `#107C10`, add a chrome ring, glossy bevel or drop shadow, or turn the A into an X.
- ❌ Let the A cut break out of the sphere, or rotate or skew the A.
- ❌ Swap the gradient direction (green is always top-left, blue bottom-right) or recolour it.
- ❌ Put the play-cut launcher symbol on the toolkit (Any360) itself. The play button means "the launcher".
- ❌ Re-type the wordmark in another font, or set "360" in green or in an Xbox-style face.
- ❌ Use the Xbox or Steam names or logos next to the mark in a way that suggests endorsement.
