<script setup lang="ts">
import { tr } from './i18n'
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { games } from '@any360/launcher'
import { useTvScreen } from '@any360/ui'
import ControlsEditor from './ControlsEditor.vue'

/** The remap page full screen, for Big Picture: B (or Échap outside a choice) goes back to the settings it was opened from. */
const route = useRoute()
const router = useRouter()
const game = computed(() => (typeof route.query.game === 'string' ? games.value.find(g => g.id === route.query.game) : undefined))
const close = () => router.push({ path: '/bigpicture', query: { settings: 'controls', ...(game.value ? { game: game.value.id } : {}) } })

// A TV screen like Big Picture's own: full screen, the UI scaled to the screen.
useTvScreen()
</script>

<template>
  <main class="flex h-screen flex-col bg-base-100">
    <header class="flex items-center gap-3 px-10 pt-6">
      <h1 class="font-display text-2xl font-semibold">{{ tr('controls.title') }}</h1>
      <span v-if="game" class="text-base-content/60">{{ game.title }}</span>
    </header>
    <ControlsEditor :game="game" fullscreen class="min-h-0 flex-1" @close="close" />
  </main>
</template>
