<script setup lang="ts">
import type { Game } from '../types'
import GameCapsule from './GameCapsule.vue'

/**
 * A titled horizontal row of capsules — "Récents" in the library, every row
 * of Big Picture. daisyUI's carousel does the scrolling and snapping; focus
 * moving along the row scrolls it into view by itself. tv (Big Picture):
 * capsules lit on focus, with room around them for the enlarged one.
 */
withDefaults(defineProps<{ title: string; games: Game[]; size?: 'md' | 'lg'; tv?: boolean }>(), { size: 'md', tv: false })
defineEmits<{ open: [game: Game] }>()
</script>

<template>
  <section class="flex flex-col gap-3">
    <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">
      {{ title }} <span class="text-base-content/40">({{ games.length }})</span>
    </h2>
    <div data-nav-line class="carousel carousel-start" :class="tv ? 'gap-6 p-6 -m-6' : 'gap-4 p-2 -m-2'">
      <div
        v-for="game in games"
        :key="game.id"
        class="carousel-item"
        :class="tv ? 'w-36' : size === 'lg' ? 'w-44' : 'w-32'"
      >
        <GameCapsule :game="game" :size="size" :hover3d="!tv && size !== 'lg'" :tv="tv" @open="$emit('open', $event)" />
      </div>
    </div>
  </section>
</template>
