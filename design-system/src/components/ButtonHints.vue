<script setup lang="ts">
import ButtonGlyph from './ButtonGlyph.vue'

/** Big Picture's bottom bar: what each button does on this screen. */
defineProps<{ hints: { button: string; label: string }[] }>()
</script>

<template>
  <footer class="flex justify-end gap-6 border-t border-base-content/5 bg-base-300 px-8 py-3">
    <span v-for="hint in hints" :key="hint.button" class="flex items-center gap-2 text-sm">
      <ButtonGlyph :button="hint.button" /> {{ hint.label }}
    </span>
  </footer>
</template>
