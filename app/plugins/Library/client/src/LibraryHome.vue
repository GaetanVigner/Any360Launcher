<script setup lang="ts">
import { computed, ref } from 'vue'
import { useRouter } from 'vue-router'
import { FolderOpen, Plus, Store } from 'lucide-vue-next'
import { formatNumber, GameCapsule, GameShelf, LibrarySidebar, type Game } from '@any360/ui'
import { games, sections, status } from '@any360/launcher'
import AddGameDialog from './AddGameDialog.vue'
import { t } from './i18n'

/** The library home: list + search on the left, "Récents" and the full grid. */
const router = useRouter()
const query = ref('')
const adding = ref(false)
// The Store module, when the edition has it, is where games come from.
const store = computed(() => sections.find(s => s.id === 'store'))

const filtered = computed(() => {
  const q = query.value.trim().toLowerCase()
  return q ? games.value.filter(g => g.title.toLowerCase().includes(q)) : games.value
})
const recent = computed(() => filtered.value.filter(g => g.lastPlayed))

/** The empty library's text before and after the manifest's file name (shown as code). */
const emptyText = () => t('library.home.emptyText', { file: '\u0000' }).split('\u0000')

const open = (game: Game) => router.push({ name: 'game', params: { id: game.id } })
</script>

<template>
  <div class="flex h-full">
    <LibrarySidebar v-model:query="query" :games="games" @select="open" />

    <main class="flex flex-1 flex-col gap-8 overflow-y-auto p-6">
      <div v-if="status.loading" class="grid grid-cols-[repeat(auto-fill,minmax(8rem,1fr))] gap-5">
        <div v-for="i in 6" :key="i" class="skeleton aspect-[2/3] w-full" />
      </div>

      <div v-else-if="status.error" role="alert" class="alert alert-error alert-soft">{{ status.error }}</div>

      <div v-else-if="games.length === 0" class="hero mt-16">
        <div class="hero-content text-center">
          <div class="max-w-md">
            <FolderOpen class="mx-auto size-12 text-base-content/40" aria-hidden="true" />
            <h1 class="mt-4 font-display text-2xl font-semibold">{{ t('library.home.emptyTitle') }}</h1>
            <p class="mt-2 text-base-content/70">
              {{ emptyText()[0] }}<code class="text-primary">any360.game.json</code>{{ emptyText()[1] }}
            </p>
            <div class="mt-6 flex flex-wrap justify-center gap-2">
              <button v-if="store" type="button" class="btn btn-primary gap-2" data-nav @click="router.push(store.to)">
                <Store class="size-4" aria-hidden="true" /> {{ t('library.home.browseStore') }}
              </button>
              <button type="button" class="btn gap-2" :class="store ? '' : 'btn-primary'" data-nav @click="adding = true">
                <Plus class="size-4" aria-hidden="true" /> {{ t('library.home.addGame') }}
              </button>
            </div>
          </div>
        </div>
      </div>

      <template v-else>
        <GameShelf v-if="recent.length" :title="t('library.home.recent')" :games="recent" @open="open" />

        <section class="flex flex-col gap-3">
          <div class="flex items-center gap-3">
            <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">
              {{ t('library.home.allGames') }} <span class="text-base-content/40">({{ formatNumber(filtered.length) }})</span>
            </h2>
            <button type="button" class="btn btn-ghost btn-sm ml-auto gap-2" data-nav @click="adding = true">
              <Plus class="size-4" aria-hidden="true" /> {{ t('library.home.addGame') }}
            </button>
          </div>
          <div class="grid grid-cols-[repeat(auto-fill,minmax(8rem,1fr))] gap-5">
            <GameCapsule v-for="game in filtered" :key="game.id" :game="game" @open="open" />
          </div>
          <div v-if="filtered.length === 0" role="alert" class="alert alert-soft">
            {{ t('library.home.noMatch', { query }) }}
          </div>
        </section>
      </template>
    </main>

    <AddGameDialog v-model:open="adding" />
  </div>
</template>
