<script setup lang="ts">
import { computed } from 'vue'

/**
 * A gamepad button as a neutral glyph: face buttons are round letters, the
 * rest small labelled keys. Deliberately not any console maker's coloured
 * artwork — the same glyphs serve every controller.
 */
const props = defineProps<{ button: string }>()

const face = computed(() => ['A', 'B', 'X', 'Y'].includes(props.button))
</script>

<template>
  <span
    v-if="face"
    class="inline-grid size-6 place-items-center rounded-full bg-base-content text-xs font-bold text-base-100"
  >{{ button }}</span>
  <kbd v-else class="kbd kbd-sm">{{ button }}</kbd>
</template>
