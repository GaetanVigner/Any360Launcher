<script setup lang="ts">
import { onMounted } from 'vue'
import { useRouter } from 'vue-router'
import type { Game } from '@any360/ui'
import ControlsEditor from './ControlsEditor.vue'

/**
 * Options › Contrôles: the remap page inside the options window; in Big Picture, the same page full screen (the
 * window closes and the page opens over the whole screen).
 */
const props = defineProps<{ game?: Game }>()
const router = useRouter()
const bigPicture = location.hash.startsWith('#/bigpicture')

onMounted(() => {
  if (bigPicture) {
    document.querySelector<HTMLDialogElement>('dialog[open]')?.close()
    void router.push({ name: 'controls', query: props.game ? { game: props.game.id } : {} })
  }
})
</script>

<template>
  <ControlsEditor v-if="!bigPicture" :game="game" class="py-2" />
</template>
