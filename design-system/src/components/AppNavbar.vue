<script setup lang="ts">
import { t } from '../i18n'
import { Settings } from 'lucide-vue-next'

/**
 * The desktop title bar, Steam's layout: wordmark, top-level sections as
 * large tabs, then actions and the options gear. Sections and actions come
 * from the app — in the launcher, from whichever modules the edition has
 * (Library adds "Bibliothèque", Big Picture its button…), so a one-game
 * standalone launcher shows just the wordmark and the gear.
 */
defineProps<{
  sections?: { id: string; label: string }[]
  active?: string
}>()
defineEmits<{ navigate: [id: string]; options: [] }>()
</script>

<template>
  <header class="navbar min-h-12 gap-4 border-b border-base-content/5 bg-base-300 px-4">
    <span class="font-display text-lg tracking-tight">Any<span class="text-primary">360</span></span>

    <nav v-if="sections?.length" class="tabs tabs-border" role="tablist" :aria-label="t('ui.navbar.sections')">
      <button
        v-for="item in sections"
        :key="item.id"
        type="button"
        role="tab"
        class="tab font-semibold uppercase tracking-wide"
        :class="{ 'tab-active': item.id === active }"
        :aria-selected="item.id === active"
        @click="$emit('navigate', item.id)"
      >{{ item.label }}</button>
    </nav>

    <div class="ml-auto flex items-center gap-1">
      <!-- Module actions (Big Picture, downloads, notifications…). -->
      <slot />
      <button type="button" class="btn btn-ghost btn-sm btn-square" :aria-label="t('ui.navbar.options')" :title="t('ui.navbar.options')" @click="$emit('options')">
        <Settings class="size-4" />
      </button>
    </div>
  </header>
</template>
