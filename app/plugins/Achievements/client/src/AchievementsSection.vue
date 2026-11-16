<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { Trophy } from 'lucide-vue-next'
import { AchievementList, percent, type Game } from '@any360/ui'
import { getAchievements, toAchievements, type AchievementSummary, type Filter } from './achievements'

/**
 * A game page's "Succès": all of them, unlocked first with their date, then
 * the ones still to get (secret ones keep their secret), with the count and
 * the gamerscore. Hidden for a game without an achievements list.
 */
const props = defineProps<{ game: Game }>()
const summary = ref<AchievementSummary | null>(null)
const filter = ref<Filter>('all')

// Read again when the game changes, and when its state or counts do: the list
// appears once the disc is activated, and new unlocks show after a session.
watch(() => [props.game.id, props.game.state, props.game.achievements?.total, props.game.achievements?.unlocked] as const, async ([id], previous) => {
  if (previous?.[0] !== id) {
    summary.value = null
    filter.value = 'all'
  }
  try {
    summary.value = await getAchievements(id)
  } catch {
    summary.value = null
  }
}, { immediate: true })

const shown = computed(() => (summary.value ? toAchievements(summary.value.items, filter.value) : []))
const filters: { id: Filter; label: string }[] = [
  { id: 'all', label: 'Tous' },
  { id: 'unlocked', label: 'Débloqués' },
  { id: 'locked', label: 'À obtenir' },
]
</script>

<template>
  <section v-if="summary && summary.total > 0" class="flex flex-col gap-3">
    <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">Succès</h2>
    <div class="card bg-base-200">
      <div class="card-body gap-4">
        <div class="flex flex-wrap items-center gap-6">
          <div class="flex items-center gap-3">
            <Trophy class="size-6 text-warning" aria-hidden="true" />
            <div>
              <p class="font-display text-lg font-semibold">{{ summary.unlocked }} / {{ summary.total }}</p>
              <p class="text-xs text-base-content/60">{{ summary.gamerscore }} / {{ summary.gamerscoreTotal }} G</p>
            </div>
          </div>
          <progress
            class="progress progress-warning w-48"
            :value="summary.unlocked"
            :max="summary.total"
            :aria-label="`${percent(summary.unlocked, summary.total)} % des succès`"
          />
          <div role="tablist" class="tabs tabs-box tabs-sm ml-auto">
            <button
              v-for="f in filters"
              :key="f.id"
              type="button"
              role="tab"
              data-nav
              class="tab"
              :class="{ 'tab-active': filter === f.id }"
              :aria-selected="filter === f.id"
              @click="filter = f.id"
            >{{ f.label }}</button>
          </div>
        </div>
        <AchievementList v-if="shown.length" :achievements="shown" />
        <p v-else class="text-sm text-base-content/60">
          {{ filter === 'unlocked' ? 'Aucun succès débloqué pour l’instant.' : 'Tous les succès sont débloqués.' }}
        </p>
      </div>
    </div>
  </section>
</template>
