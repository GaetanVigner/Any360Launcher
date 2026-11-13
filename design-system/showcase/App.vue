<script setup lang="ts">
import { onBeforeUnmount, ref, watchEffect } from 'vue'
import { Tv } from 'lucide-vue-next'
import { AppNavbar, type Game } from '@any360/ui'
import { games } from './data'
import LibraryView from './views/LibraryView.vue'
import GameView from './views/GameView.vue'
import ThemeView from './views/ThemeView.vue'
import BigPictureView from './views/BigPictureView.vue'
import OptionsDialog from './views/OptionsDialog.vue'

/**
 * The showcase: the launcher's real screens on sample data, navigated the way
 * the launcher will be — Bibliothèque in the title bar goes back to the grid,
 * a game opens its page, the gear opens the options (global from the title
 * bar, per game from a game page).
 *
 * Big Picture scales the whole UI by raising the root font size — every
 * daisyUI and Tailwind size is in rem, so nothing else has to change.
 *
 * #theme shows the theme gallery: a development page, not part of the app.
 */
const bigPicture = ref(false)
const section = ref('library')
const sections = [{ id: 'library', label: 'Bibliothèque' }, { id: 'store', label: 'Magasin' }]
const selected = ref<Game | null>(null)
const optionsOpen = ref(false)
const optionsGame = ref<Game | undefined>()
const themeGallery = ref(location.hash === '#theme')

const onHash = () => (themeGallery.value = location.hash === '#theme')
window.addEventListener('hashchange', onHash)
onBeforeUnmount(() => window.removeEventListener('hashchange', onHash))

watchEffect(() => document.documentElement.classList.toggle('text-[20px]', bigPicture.value))

function navigate(target: string) {
  section.value = target
  selected.value = null
}

function openOptions(game?: Game) {
  optionsGame.value = game
  optionsOpen.value = true
}
</script>

<template>
  <ThemeView v-if="themeGallery" />

  <BigPictureView v-else-if="bigPicture" :games="games" @exit="bigPicture = false" />

  <div v-else class="flex h-screen flex-col">
    <AppNavbar :sections="sections" :active="section" @navigate="navigate" @options="openOptions()">
      <button type="button" class="btn btn-secondary btn-sm gap-2" @click="bigPicture = true">
        <Tv class="size-4" aria-hidden="true" /> Big Picture
      </button>
    </AppNavbar>

    <div class="min-h-0 flex-1">
      <GameView
        v-if="selected"
        :game="selected"
        :games="games"
        @select="selected = $event"
        @settings="openOptions(selected ?? undefined)"
      />
      <LibraryView v-else :games="games" @open="selected = $event" />
    </div>
  </div>

  <OptionsDialog v-model:open="optionsOpen" :game="optionsGame" />
</template>
