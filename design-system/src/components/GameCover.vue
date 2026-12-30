<script setup lang="ts">
import { computed } from 'vue'
import { hueOf } from '../format'

/**
 * A game's artwork, portrait (cover) or wide (hero). Shows the real image
 * when there is one; otherwise a generated gradient with the title, and the
 * game's own icon from the player's disc (icon) in its middle when there is
 * one, so a library of games without artwork still reads as a library.
 */
const props = withDefaults(defineProps<{
  id: string
  title: string
  src?: string
  icon?: string
  variant?: 'cover' | 'hero'
}>(), { variant: 'cover' })

const hue = computed(() => hueOf(props.id))
const gradientId = computed(() => `cover-${props.id}-${props.variant}`)

/** The title broken into lines of about 14 characters, bottom-aligned. */
const lines = computed(() => {
  const result: string[] = []
  for (const word of props.title.split(" ")) {
    const last = result.at(-1)
    if (last !== undefined && (last + " " + word).length <= 14) {
      result[result.length - 1] = last + " " + word
    } else {
      result.push(word)
    }
  }
  return result
})
</script>

<template>
  <img
    v-if="src"
    :src="src"
    :alt="title"
    loading="lazy"
    decoding="async"
    class="size-full object-cover"
  />
  <svg
    v-else
    class="size-full"
    :viewBox="variant === 'cover' ? '0 0 200 300' : '0 0 680 200'"
    preserveAspectRatio="xMidYMid slice"
    role="img"
    :aria-label="title"
  >
    <defs>
      <linearGradient :id="gradientId" x1="0" y1="0" x2="1" y2="1">
        <stop offset="0" :stop-color="`hsl(${hue} 55% 38%)`" />
        <stop offset="1" :stop-color="`hsl(${(hue + 50) % 360} 60% 14%)`" />
      </linearGradient>
    </defs>
    <rect width="100%" height="100%" :fill="`url(#${gradientId})`" />
    <image
      v-if="icon"
      :href="icon"
      :x="variant === 'cover' ? 60 : 290"
      :y="variant === 'cover' ? 70 : 50"
      width="80"
      height="80"
      preserveAspectRatio="xMidYMid meet"
      data-testid="cover-icon"
    />
    <text
      v-if="variant === 'cover'"
      x="16"
      :y="276 - (lines.length - 1) * 26"
      fill="white"
      fill-opacity="0.92"
      font-size="22"
      font-weight="700"
      class="font-sans"
    >
      <tspan v-for="(line, index) in lines" :key="index" x="16" :dy="index === 0 ? 0 : 26">{{ line }}</tspan>
    </text>
  </svg>
</template>
