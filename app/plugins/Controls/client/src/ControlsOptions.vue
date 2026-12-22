<script setup lang="ts">
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { OptionRow, type Game } from '@any360/ui'
import { tr } from './i18n'
import ControlsEditor from './ControlsEditor.vue'

/**
 * Options › Contrôles: the remap page inside the options window; in Big Picture (or over its pages), a line that opens
 * the same page over the whole screen. B there comes back to this line.
 */
const props = defineProps<{ game?: Game }>()
const route = useRoute()
const router = useRouter()
const bigPicture = computed(() => route.path.startsWith('/bigpicture'))

function open() {
  document.querySelector<HTMLDialogElement>('dialog[open]')?.close()
  void router.push({ name: 'controls', query: props.game ? { game: props.game.id } : {} })
}
</script>

<template>
  <OptionRow v-if="bigPicture" :label="tr('controls.title')">
    <button type="button" class="btn btn-primary btn-lg w-[26rem]" data-nav data-open-controls @click="open">{{ tr('controls.hints.choose') }}</button>
  </OptionRow>
  <ControlsEditor v-else :game="game" class="py-2" />
</template>
