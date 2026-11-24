<script setup lang="ts">
import { TARGETS, type Target } from './layout'
import { ANCHORS, VIEWBOX } from './anchors'
import { glyphUrl } from './glyphs'

/**
 * The Xbox 360 controller the title reads (an original drawing, not the maker's art): each control at its place with
 * its Xbox 360 glyph, the selected one ringed, the ones sharing a button ringed in red.
 */
defineProps<{ selected?: Target | null; errors?: Set<Target> }>()

const glyph = (own: (typeof TARGETS)[number]['own']) => glyphUrl('xbox360', own)
const guide = glyphUrl('xbox360', 'guide')
</script>

<template>
  <svg :viewBox="`0 0 ${VIEWBOX.width} ${VIEWBOX.height}`" class="h-full w-full" role="img" aria-label="Manette Xbox 360" data-diagram>
    <!-- Triggers and bumpers, behind the body. -->
    <path d="M118 66 C120 30 140 22 160 22 C182 22 196 34 196 66 Z" class="fill-base-300 stroke-base-content/30" stroke-width="2" />
    <path d="M482 66 C480 30 460 22 440 22 C418 22 404 34 404 66 Z" class="fill-base-300 stroke-base-content/30" stroke-width="2" />
    <path d="M110 100 C116 80 150 72 214 78 L214 98 C170 96 140 100 120 108 Z" class="fill-base-300 stroke-base-content/30" stroke-width="2" />
    <path d="M490 100 C484 80 450 72 386 78 L386 98 C430 96 460 100 480 108 Z" class="fill-base-300 stroke-base-content/30" stroke-width="2" />
    <!-- Body and grips. -->
    <path
      d="M150 96 C200 82 400 82 450 96 C520 108 560 170 574 262 C588 348 560 404 514 404 C478 404 456 372 432 330
         C414 298 384 288 300 288 C216 288 186 298 168 330 C144 372 122 404 86 404 C40 404 12 348 26 262 C40 170 80 108 150 96 Z"
      class="fill-base-200 stroke-base-content/40" stroke-width="2.5"
    />
    <!-- Wells: sticks, D-pad, face buttons, centre. -->
    <circle cx="178" cy="176" r="40" class="fill-base-300" />
    <circle cx="368" cy="262" r="40" class="fill-base-300" />
    <circle cx="232" cy="262" r="40" class="fill-base-300" />
    <circle cx="424" cy="176" r="52" class="fill-base-300" />
    <path d="M224 230 h16 v24 h24 v16 h-24 v24 h-16 v-24 h-24 v-16 h24 Z" class="fill-base-content/25" />
    <circle cx="178" cy="176" r="26" class="fill-base-content/20 stroke-base-content/40" stroke-width="2" />
    <circle cx="368" cy="262" r="26" class="fill-base-content/20 stroke-base-content/40" stroke-width="2" />
    <image v-if="guide" :href="guide" x="282" y="130" width="36" height="36" />

    <g v-for="t in TARGETS" :key="t.id" :data-anchor="t.id">
      <image
        v-if="glyph(t.own) && !['ls', 'rs', 'up', 'down', 'left', 'right'].includes(t.id)"
        :href="glyph(t.own)!" :x="ANCHORS[t.id].x - ANCHORS[t.id].r" :y="ANCHORS[t.id].y - ANCHORS[t.id].r"
        :width="ANCHORS[t.id].r * 2" :height="ANCHORS[t.id].r * 2"
      />
      <circle
        v-if="selected === t.id || errors?.has(t.id)"
        :cx="ANCHORS[t.id].x" :cy="ANCHORS[t.id].y" :r="ANCHORS[t.id].r + 5" fill="none" stroke-width="3.5"
        :class="errors?.has(t.id) ? 'stroke-error' : 'stroke-primary'"
      />
    </g>
  </svg>
</template>
