<script setup lang="ts">
import { useId } from 'vue'
import { TARGETS, type Target } from './layout'
import { ANCHORS, GUIDE, lightArc, VIEWBOX } from './anchors'
import { glyphUrl } from './glyphs'
import { PLAYER_COLORS } from './players'
import { t } from './i18n'

/**
 * The Xbox 360 controller the title reads, an original drawing of its shape (no maker's logo or art): two shoulder
 * humps with the triggers on top and the bumpers round the corners, short rounded grips with the darker lower shell
 * along the arch, the left stick and the
 * face buttons high, the guide button between them with Back and Start on its sides, the D-pad disc and the right
 * stick below. Each control carries its Xbox 360 glyph; the selected one is ringed in the page's accent, the ones
 * sharing a button in red. The ring of light around the guide button lights the edited player's quarter (numbered 1 to
 * 4, as the console did).
 */
defineProps<{ selected?: Target | null; errors?: Set<Target>; accent?: string; player?: number | null }>()

const clip = `controller-body-${useId()}`
const glyph = (own: (typeof TARGETS)[number]['own']) => glyphUrl('xbox360', own)
const guide = glyphUrl('xbox360', 'guide')
const mirror = (d: string) => d.replace(/(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)/g, (_, x, y) => `${600 - Number(x)},${y}`)

const trigger = 'M98,58 C98,30 106,14 124,12 L148,12 C164,14 168,30 166,58 Z'
const bumper = 'M28,96 C42,66 76,48 118,44 C152,42 184,48 208,58 L206,76 C178,66 150,62 118,64 C84,66 58,80 44,104 Z'
const body = `M300,80 C262,78 238,74 216,66 C182,54 152,48 114,50 C68,52 36,66 22,94 C6,130 0,200 4,262
  C8,330 22,388 52,404 C82,420 110,400 130,368 C148,340 172,312 214,300 C252,290 280,290 300,290
  C320,290 348,290 386,300 C428,312 452,340 470,368 C490,400 518,420 548,404 C578,388 592,330 596,262
  C600,200 594,130 578,94 C564,66 532,52 486,50 C448,48 418,54 384,66 C362,74 338,78 300,80 Z`
/** The darker lower shell: a band along the grips and the arch between them, inside the body. */
const shell = `M-10,280 C-4,370 26,416 58,410 C88,416 112,396 130,368 C150,338 174,312 214,300 C252,290 348,290 386,300
  C426,312 450,338 470,368 C488,396 512,416 542,410 C574,416 604,370 610,280`
const plain = new Set<Target>(['ls', 'rs', 'up', 'down', 'left', 'right'])
const numbers = [
  { n: 1, x: GUIDE.x - 27, y: GUIDE.y - 24 }, { n: 2, x: GUIDE.x + 27, y: GUIDE.y - 24 },
  { n: 3, x: GUIDE.x - 27, y: GUIDE.y + 32 }, { n: 4, x: GUIDE.x + 27, y: GUIDE.y + 32 },
]
</script>

<template>
  <svg :viewBox="`0 0 ${VIEWBOX.width} ${VIEWBOX.height}`" class="h-full w-full" role="img" :aria-label="t('controls.diagram')" data-diagram>
    <defs>
      <clipPath :id="clip"><path :d="body" /></clipPath>
    </defs>
    <!-- Triggers, then bumpers, on the top corners, behind the body. -->
    <path :d="trigger" class="fill-base-300 stroke-base-content/30" stroke-width="2" />
    <path :d="mirror(trigger)" class="fill-base-300 stroke-base-content/30" stroke-width="2" />
    <path :d="bumper" class="fill-base-content/15 stroke-base-content/40" stroke-width="2" />
    <path :d="mirror(bumper)" class="fill-base-content/15 stroke-base-content/40" stroke-width="2" />
    <!-- Body, its darker lower shell (inside the body), and the outline over both. -->
    <path :d="body" class="fill-base-200" />
    <path :d="shell" fill="none" class="stroke-base-300" stroke-width="30" stroke-linecap="round" :clip-path="`url(#${clip})`" />
    <path :d="body" fill="none" class="stroke-base-content/40" stroke-width="2.5" />

    <!-- Left stick: collar and cap. -->
    <circle :cx="ANCHORS.ls.x" :cy="ANCHORS.ls.y" r="46" class="fill-base-300 stroke-base-content/20" stroke-width="2" />
    <circle :cx="ANCHORS.ls.x" :cy="ANCHORS.ls.y" r="30" class="fill-base-content/25 stroke-base-content/40" stroke-width="2" />
    <circle :cx="ANCHORS.ls.x" :cy="ANCHORS.ls.y" r="21" fill="none" class="stroke-base-content/15" stroke-width="2" />
    <!-- D-pad: well, disc, cross. -->
    <circle :cx="ANCHORS.up.x" :cy="ANCHORS.left.y" r="46" class="fill-base-300 stroke-base-content/20" stroke-width="2" />
    <circle :cx="ANCHORS.up.x" :cy="ANCHORS.left.y" r="36" class="fill-base-content/20" />
    <path
      :d="`M${ANCHORS.up.x - 9},${ANCHORS.left.y - 32} h18 v23 h23 v18 h-23 v23 h-18 v-23 h-23 v-18 h23 Z`"
      class="fill-base-content/30"
    />
    <!-- Right stick. -->
    <circle :cx="ANCHORS.rs.x" :cy="ANCHORS.rs.y" r="46" class="fill-base-300 stroke-base-content/20" stroke-width="2" />
    <circle :cx="ANCHORS.rs.x" :cy="ANCHORS.rs.y" r="30" class="fill-base-content/25 stroke-base-content/40" stroke-width="2" />
    <circle :cx="ANCHORS.rs.x" :cy="ANCHORS.rs.y" r="21" fill="none" class="stroke-base-content/15" stroke-width="2" />
    <!-- Back and Start pads, the guide button and its ring of player lights. -->
    <rect :x="ANCHORS.back.x - 24" :y="ANCHORS.back.y - 15" width="48" height="30" rx="15" class="fill-base-300" />
    <rect :x="ANCHORS.start.x - 24" :y="ANCHORS.start.y - 15" width="48" height="30" rx="15" class="fill-base-300" />
    <circle :cx="GUIDE.x" :cy="GUIDE.y" :r="GUIDE.ring + 7" class="fill-base-300" />
    <path
      v-for="n in 4" :key="n" :d="lightArc(n - 1)" fill="none" stroke-width="5" stroke-linecap="round"
      :stroke="player === n - 1 ? PLAYER_COLORS[n - 1] : 'currentColor'" :class="player === n - 1 ? '' : 'text-base-content/15'"
      :data-light="n"
    />
    <text
      v-for="l in numbers" :key="l.n" :x="l.x" :y="l.y" text-anchor="middle" font-size="11" font-weight="700"
      :fill="player === l.n - 1 ? PLAYER_COLORS[l.n - 1] : 'currentColor'" :class="player === l.n - 1 ? '' : 'text-base-content/40'"
    >{{ l.n }}</text>
    <image v-if="guide" :href="guide" :x="GUIDE.x - GUIDE.r" :y="GUIDE.y - GUIDE.r" :width="GUIDE.r * 2" :height="GUIDE.r * 2" />

    <g v-for="t in TARGETS" :key="t.id" :data-anchor="t.id">
      <image
        v-if="glyph(t.own) && !plain.has(t.id)"
        :href="glyph(t.own)!" :x="ANCHORS[t.id].x - ANCHORS[t.id].r" :y="ANCHORS[t.id].y - ANCHORS[t.id].r"
        :width="ANCHORS[t.id].r * 2" :height="ANCHORS[t.id].r * 2"
      />
      <circle
        v-if="selected === t.id || errors?.has(t.id)"
        :cx="ANCHORS[t.id].x" :cy="ANCHORS[t.id].y" :r="ANCHORS[t.id].r + 5" fill="none" stroke-width="3.5"
        :stroke="errors?.has(t.id) ? 'var(--color-error)' : accent ?? 'var(--color-primary)'"
      />
    </g>
  </svg>
</template>
