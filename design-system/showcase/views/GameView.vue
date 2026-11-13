<script setup lang="ts">
import { ref } from 'vue'
import { AchievementList, GameHero, LibrarySidebar, UpdateTimeline, type Game } from '@any360/ui'
import { achievements, releases } from '../data'

/** A game page: hero + action bar, then achievements and update history side by side. */
defineProps<{ game: Game; games: Game[] }>()
defineEmits<{ select: [game: Game]; settings: [] }>()

const query = ref('')
</script>

<template>
  <div class="flex h-full">
    <LibrarySidebar v-model:query="query" :games="games" :selected-id="game.id" @select="$emit('select', $event)" />

    <main class="flex-1 overflow-y-auto">
      <GameHero :game="game" @settings="$emit('settings')" />

      <div class="grid gap-6 p-6 xl:grid-cols-[3fr_2fr]">
        <section class="flex flex-col gap-3">
          <div class="flex items-baseline justify-between">
            <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">Succès</h2>
            <button type="button" class="btn btn-link btn-xs">Tout voir</button>
          </div>
          <AchievementList :achievements="achievements" />
        </section>

        <section class="flex flex-col gap-3">
          <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">Mises à jour</h2>
          <div class="card bg-base-200">
            <div class="card-body">
              <UpdateTimeline :releases="releases" />
            </div>
          </div>
        </section>
      </div>
    </main>
  </div>
</template>
