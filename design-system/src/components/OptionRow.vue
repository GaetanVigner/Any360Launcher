<script setup lang="ts">
import { RotateCcw } from 'lucide-vue-next'

/**
 * One option: label and help on the left, its control (default slot) on the
 * right. In the global options that is all. In a game's options it also says
 * where the value comes from — "Global" (inherited) or "Personnalisé" (set
 * for this game) — with a button to go back to the global value, which is how
 * per-game overrides stay visible and undoable.
 */
withDefaults(defineProps<{
  label: string
  description?: string
  scope?: 'global' | 'game'
  overridden?: boolean
}>(), { scope: 'global', overridden: false })

defineEmits<{ reset: [] }>()
</script>

<template>
  <div class="flex flex-wrap items-center gap-x-6 gap-y-2 border-b border-base-content/5 py-4 last:border-b-0">
    <div class="min-w-48 flex-1">
      <p class="font-medium">{{ label }}</p>
      <p v-if="description" class="text-xs text-base-content/60">{{ description }}</p>
    </div>

    <div class="flex items-center gap-3">
      <slot />
    </div>

    <div v-if="scope === 'game'" class="flex w-40 items-center justify-end gap-1">
      <template v-if="overridden">
        <span class="badge badge-primary badge-soft badge-sm">Personnalisé</span>
        <button
          type="button"
          data-nav
          class="btn btn-ghost btn-xs btn-square"
          aria-label="Revenir au réglage global"
          title="Revenir au réglage global"
          @click="$emit('reset')"
        ><RotateCcw class="size-3.5" /></button>
      </template>
      <span v-else class="text-xs text-base-content/50">Global</span>
    </div>
  </div>
</template>
