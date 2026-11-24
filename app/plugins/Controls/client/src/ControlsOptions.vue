<script setup lang="ts">
import { computed, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import type { Game } from '@any360/ui'
import ControlsEditor from './ControlsEditor.vue'

/**
 * Options › Contrôles: the remap page inside the options window; in Big Picture (or over its pages), the same page
 * full screen (the window closes and the page opens over the whole screen).
 */
const props = defineProps<{ game?: Game }>()
const route = useRoute()
const router = useRouter()
const bigPicture = computed(() => route.path.startsWith('/bigpicture'))

watch(bigPicture, value => {
  if (value) {
    document.querySelector<HTMLDialogElement>('dialog[open]')?.close()
    void router.push({ name: 'controls', query: props.game ? { game: props.game.id } : {} })
  }
}, { immediate: true })
</script>

<template>
  <ControlsEditor v-if="!bigPicture" :game="game" class="py-2" />
</template>
