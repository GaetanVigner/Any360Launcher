<script setup lang="ts">
import { computed, nextTick, onMounted, ref } from 'vue'
import { Battery, Clock, Play, Search, Trophy } from 'lucide-vue-next'
import {
  ButtonHints, GameCover, GameShelf, formatPlaytime, useGamepad, useSpatialNav, type Game,
} from '@any360/ui'

/**
 * Big Picture: the same games for a TV or a Steam Deck. Everything is a
 * focus stop reachable with the D-pad; the hero follows the focused game.
 * Scale comes from the root font size (set by App), not from this screen.
 */
const props = defineProps<{ games: Game[] }>()
const emit = defineEmits<{ exit: [] }>()

const root = ref<HTMLElement | null>(null)
const focused = ref<Game>(props.games[0]!)
const recent = computed(() => props.games.filter(g => g.lastPlayed))

const { move, focusFirst } = useSpatialNav(root, { onBack: () => emit('exit') })
const { connected } = useGamepad({ move, back: () => emit('exit') })

function onFocusIn(event: FocusEvent) {
  const title = (event.target as HTMLElement).closest('button')?.querySelector('p')?.textContent
  const game = props.games.find(g => g.title === title)
  if (game) {
    focused.value = game
  }
}

onMounted(async () => {
  await nextTick()
  focusFirst()
})
</script>

<template>
  <div ref="root" class="flex h-screen flex-col bg-base-100" @focusin="onFocusIn">
    <header class="flex items-center gap-6 px-10 py-5">
      <span class="font-display text-2xl font-semibold tracking-tight">Any<span class="text-primary">360</span></span>
      <nav class="flex gap-2">
        <button type="button" data-nav class="btn btn-ghost btn-active">Accueil</button>
        <button type="button" data-nav class="btn btn-ghost">Bibliothèque</button>
        <button type="button" data-nav class="btn btn-ghost">Magasin</button>
        <button type="button" data-nav class="btn btn-ghost gap-2"><Search class="size-5" /> Rechercher</button>
      </nav>
      <div class="ml-auto flex items-center gap-4 text-sm text-base-content/70">
        <span class="badge" :class="connected ? 'badge-success badge-soft' : 'badge-ghost'">
          {{ connected ? 'Manette connectée' : 'Clavier : flèches, Entrée, Échap' }}
        </span>
        <Battery class="size-5" aria-label="Batterie" />
        <span>21:42</span>
      </div>
    </header>

    <section class="relative mx-10 overflow-hidden rounded-box">
      <div class="h-[13rem] w-full">
        <GameCover :id="focused.id" :title="focused.title" :src="focused.heroUrl" variant="hero" />
      </div>
      <div class="absolute inset-0 flex flex-col justify-end gap-3 bg-linear-to-r from-base-300/90 via-base-300/40 to-transparent p-8">
        <h1 class="font-display text-4xl font-bold text-white">{{ focused.title }}</h1>
        <div class="flex items-center gap-6 text-sm text-base-content/80">
          <span v-if="focused.playtimeMinutes !== undefined" class="flex items-center gap-2"><Clock class="size-4" /> {{ formatPlaytime(focused.playtimeMinutes) }}</span>
          <span v-if="focused.achievements" class="flex items-center gap-2"><Trophy class="size-4" /> {{ focused.achievements.unlocked }}/{{ focused.achievements.total }}</span>
        </div>
        <div>
          <button type="button" data-nav class="btn btn-primary btn-lg gap-2">
            <Play class="size-5" /> Jouer
          </button>
        </div>
      </div>
    </section>

    <div class="flex flex-1 scroll-pt-14 flex-col gap-8 overflow-y-auto px-10 py-6">
      <GameShelf title="Reprendre" :games="recent" size="lg" />
      <GameShelf title="Bibliothèque" :games="games" size="lg" />
    </div>

    <ButtonHints :hints="[
      { button: 'A', label: 'Sélectionner' },
      { button: 'Y', label: 'Rechercher' },
      { button: 'Start', label: 'Menu' },
      { button: 'B', label: 'Retour au bureau' },
    ]" />
  </div>
</template>
