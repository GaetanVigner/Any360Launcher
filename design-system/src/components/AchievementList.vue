<script setup lang="ts">
import { t } from '../i18n'
import { computed } from 'vue'
import { Lock, Trophy } from 'lucide-vue-next'
import type { Achievement } from '../types'

/**
 * A game's achievements: unlocked first (with their date), then the locked
 * ones, with progress when the game reports it. Hidden ones keep their secret.
 */
const props = defineProps<{ achievements: Achievement[]; limit?: number }>()

const sorted = computed(() => {
  const list = [...props.achievements].sort((a, b) => Number(!!b.unlockedAt) - Number(!!a.unlockedAt))
  return props.limit ? list.slice(0, props.limit) : list
})
</script>

<template>
  <ul class="list rounded-box bg-base-200">
    <li v-for="a in sorted" :key="a.id" class="list-row items-center">
      <img
        v-if="a.icon && !(a.hidden && !a.unlockedAt)"
        :src="a.icon"
        alt=""
        loading="lazy"
        class="size-10 rounded-field"
        :class="a.unlockedAt ? '' : 'opacity-60 grayscale'"
      />
      <div
        v-else
        class="grid size-10 place-items-center rounded-field"
        :class="a.unlockedAt ? 'bg-warning/15 text-warning' : 'bg-base-300 text-base-content/40'"
      >
        <Trophy v-if="a.unlockedAt" class="size-5" aria-hidden="true" />
        <Lock v-else class="size-5" aria-hidden="true" />
      </div>
      <div class="list-col-grow">
        <p class="font-medium" :class="a.unlockedAt ? '' : 'text-base-content/70'">
          {{ a.hidden && !a.unlockedAt ? t('ui.achievements.secret') : a.name }}
        </p>
        <p class="text-xs text-base-content/60">
          {{ a.hidden && !a.unlockedAt ? t('ui.achievements.secretHint') : a.description }}
        </p>
        <progress
          v-if="!a.unlockedAt && a.progress !== undefined"
          class="progress progress-primary mt-1 h-1 w-40"
          :value="a.progress * 100"
          max="100"
        />
      </div>
      <div class="flex flex-col items-end gap-0.5">
        <span v-if="a.gamerscore !== undefined" class="badge badge-sm" :class="a.unlockedAt ? 'badge-warning badge-soft' : 'badge-ghost'">{{ a.gamerscore }} G</span>
        <span v-if="a.unlockedAt" class="text-xs text-base-content/60">{{ a.unlockedAt }}</span>
      </div>
    </li>
  </ul>
</template>
