<script setup lang="ts">
import { t } from '../i18n'
import { computed } from 'vue'
import { Download, Play, Search } from 'lucide-vue-next'
import type { Game } from '../types'
import { hueOf } from '../format'

/**
 * The library's left column, as in Steam: a search field, then every game in
 * a compact list grouped into favourites and the rest. Filtering happens on
 * the bound query; the parent owns it so the grid can follow the same search.
 */
const props = defineProps<{ games: Game[]; selectedId?: string }>()
const query = defineModel<string>('query', { default: '' })
defineEmits<{ select: [game: Game] }>()

const filtered = computed(() => {
  const q = query.value.trim().toLowerCase()
  return q ? props.games.filter(g => g.title.toLowerCase().includes(q)) : props.games
})
const groups = computed(() => [
  { label: 'Favoris', games: filtered.value.filter(g => g.favorite) },
  { label: t('ui.library.allGames'), games: filtered.value },
].filter(group => group.games.length > 0))
</script>

<template>
  <aside class="flex h-full w-64 shrink-0 flex-col gap-3 border-r border-base-content/5 bg-base-200 p-3">
    <label class="input input-sm w-full">
      <Search class="size-4 opacity-60" aria-hidden="true" />
      <input v-model="query" type="search" :placeholder="t('ui.library.searchPlaceholder')" :aria-label="t('ui.library.search')" />
    </label>

    <div class="-mx-3 flex-1 overflow-y-auto">
      <ul v-for="group in groups" :key="group.label" class="menu menu-sm w-full">
        <li class="menu-title">{{ group.label }} ({{ group.games.length }})</li>
        <li v-for="game in group.games" :key="`${group.label}-${game.id}`">
          <button
            type="button"
            :class="{ 'menu-active': game.id === selectedId }"
            @click="$emit('select', game)"
          >
            <span
              class="mask mask-squircle size-5 shrink-0"
              :class="game.state === 'not-installed' ? 'opacity-40' : ''"
            >
              <img v-if="game.iconUrl" :src="game.iconUrl" alt="" class="size-full object-cover" />
              <svg v-else viewBox="0 0 1 1" class="size-full" aria-hidden="true">
                <rect width="1" height="1" :fill="`hsl(${hueOf(game.id)} 55% 40%)`" />
              </svg>
            </span>
            <span class="truncate" :class="game.state === 'not-installed' ? 'text-base-content/50' : ''">
              {{ game.title }}
            </span>
            <Play v-if="game.state === 'running'" class="size-3.5 text-success" :aria-label="t('ui.game.running')" />
            <Download v-else-if="game.state === 'update-available'" class="size-3.5 text-primary" :aria-label="t('ui.game.update')" />
          </button>
        </li>
      </ul>
      <p v-if="groups.length === 0" class="px-3 py-6 text-center text-sm text-base-content/60">
        {{ query.trim() ? t('ui.library.noMatch', { query }) : t('ui.library.empty') }}
      </p>
    </div>
  </aside>
</template>
