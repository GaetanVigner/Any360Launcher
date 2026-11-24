<script setup lang="ts">
import { tr } from './i18n'
import { computed, onBeforeUnmount, onMounted } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { games } from '@any360/launcher'
import ControlsEditor from './ControlsEditor.vue'

/** The remap page full screen, for Big Picture: B (or Échap outside a choice) goes back to Big Picture. */
const route = useRoute()
const router = useRouter()
const game = computed(() => (typeof route.query.game === 'string' ? games.value.find(g => g.id === route.query.game) : undefined))
const close = () => router.push('/bigpicture')

// Big Picture's size: the whole UI scaled through the root font size, as its own screen does.
onMounted(() => document.documentElement.classList.add('text-[20px]', 'any360-tv'))
onBeforeUnmount(() => document.documentElement.classList.remove('text-[20px]', 'any360-tv'))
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
