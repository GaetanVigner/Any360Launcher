<script setup lang="ts">
import { computed, ref } from 'vue'
import { ArrowDownAZ, LayoutGrid } from 'lucide-vue-next'
import { GameCapsule, GameShelf, LibrarySidebar, type Game } from '@any360/ui'

/** Desktop library: sidebar list + "Récents" shelf + full grid, one search for both. */
const props = defineProps<{ games: Game[]; selectedId?: string }>()
defineEmits<{ open: [game: Game] }>()

const query = ref('')
const filtered = computed(() => {
  const q = query.value.trim().toLowerCase()
  return q ? props.games.filter(g => g.title.toLowerCase().includes(q)) : props.games
})
const recent = computed(() => filtered.value.filter(g => g.lastPlayed))
</script>

<template>
  <div class="flex h-full">
    <LibrarySidebar v-model:query="query" :games="games" :selected-id="selectedId" @select="$emit('open', $event)" />

    <main class="flex flex-1 flex-col gap-8 overflow-y-auto p-6">
      <GameShelf v-if="recent.length" title="Récents" :games="recent" @open="$emit('open', $event)" />

      <section class="flex flex-col gap-3">
        <div class="flex items-center gap-2">
          <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">
            Tous les jeux <span class="text-base-content/40">({{ filtered.length }})</span>
          </h2>
          <div class="ml-auto join">
            <button type="button" class="btn btn-ghost btn-xs join-item gap-1"><ArrowDownAZ class="size-3.5" /> Nom</button>
            <button type="button" class="btn btn-ghost btn-xs join-item btn-active gap-1"><LayoutGrid class="size-3.5" /> Grille</button>
          </div>
        </div>
        <div class="grid grid-cols-[repeat(auto-fill,minmax(8rem,1fr))] gap-5">
          <GameCapsule v-for="game in filtered" :key="game.id" :game="game" @open="$emit('open', $event)" />
        </div>
        <div v-if="filtered.length === 0" role="alert" class="alert alert-soft">
          Aucun jeu ne correspond à « {{ query }} ».
        </div>
      </section>
    </main>
  </div>
</template>
