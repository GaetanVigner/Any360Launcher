<script setup lang="ts">
import { useId } from 'vue'
import { TARGETS, type Target } from './layout'
import { ANCHORS, GUIDE, lightArc, VIEWBOX } from './anchors'
import { glyphUrl } from './glyphs'
import { PLAYER_COLORS } from './players'

/**
 * The Xbox 360 controller the title reads, an original drawing of its shape (no maker's logo or art): wide shoulders
 * with the bumpers and triggers on the corners, long rounded grips with the darker lower shell, the left stick and the
 * face buttons high, the guide button between them with Back and Start on its sides, the D-pad disc and the right
 * stick below. Each control carries its Xbox 360 glyph; the selected one is ringed in the page's accent, the ones
 * sharing a button in red. The ring of light around the guide button lights the edited player's quarter (numbered 1 to
 * 4, as the console did).
 */
defineProps<{ selected?: Target | null; errors?: Set<Target>; accent?: string; player?: number | null }>()

const clip = `controller-lower-${useId()}`
const glyph = (own: (typeof TARGETS)[number]['own']) => glyphUrl('xbox360', own)
const guide = glyphUrl('xbox360', 'guide')
const mirror = (d: string) => d.replace(/(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)/g, (_, x, y) => `${600 - Number(x)},${y}`)

const trigger = 'M74,56 C78,26 104,10 138,10 C172,10 194,24 198,50 Z'
const bumper = 'M38,96 C48,62 76,40 116,34 C156,28 198,34 228,44 L226,62 C192,52 146,48 112,54 C82,60 62,76 54,102 Z'
const body = `M300,68 C240,62 132,46 80,54 C42,60 22,92 14,140 C4,200 2,262 16,322 C28,374 50,414 80,416
  C106,418 122,398 142,372 C162,346 192,314 232,304 C262,298 282,296 300,296 C318,296 338,298 368,304
  C408,314 438,346 458,372 C478,398 494,418 520,416 C550,414 572,374 584,322 C598,262 596,200 586,140
  C578,92 558,60 520,54 C468,46 360,62 300,68 Z`
const plain = new Set<Target>(['ls', 'rs', 'up', 'down', 'left', 'right'])
const numbers = [
  { n: 1, x: GUIDE.x - 27, y: GUIDE.y - 24 }, { n: 2, x: GUIDE.x + 27, y: GUIDE.y - 24 },
  { n: 3, x: GUIDE.x - 27, y: GUIDE.y + 32 }, { n: 4, x: GUIDE.x + 27, y: GUIDE.y + 32 },
]
</script>

<template>
  <svg :viewBox="`0 0 ${VIEWBOX.width} ${VIEWBOX.height}`" class="h-full w-full" role="img" aria-label="Manette Xbox 360" data-diagram>
    <defs>
      <clipPath :id="clip"><rect x="0" y="262" width="600" height="160" /></clipPath>
    </defs>
    <!-- Triggers, then bumpers, on the top corners, behind the body. -->
    <path :d="trigger" class="fill-base-300 stroke-base-content/30" stroke-width="2" />
    <path :d="mirror(trigger)" class="fill-base-300 stroke-base-content/30" stroke-width="2" />
    <path :d="bumper" class="fill-base-content/15 stroke-base-content/40" stroke-width="2" />
    <path :d="mirror(bumper)" class="fill-base-content/15 stroke-base-content/40" stroke-width="2" />
    <!-- Body, its darker lower shell, and the outline over both. -->
    <path :d="body" class="fill-base-200" />
    <path :d="body" class="fill-base-300" :clip-path="`url(#${clip})`" />
    <path d="M14,262 C120,250 210,262 300,262 C390,262 480,250 586,262" fill="none" class="stroke-base-content/15" stroke-width="2" />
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
