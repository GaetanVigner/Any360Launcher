<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { Clock, LogOut, Menu, Play, Settings, SlidersHorizontal, Store, Trophy } from 'lucide-vue-next'
import {
  ButtonHints, GameCover, GameShelf, formatPlaytime, locale, useGamepad, useSpatialNav, useTvScreen, type Game,
} from '@any360/ui'
import { games, launch, openOptions, sections } from '@any360/launcher'
import { t } from './i18n'
import { notices as moduleNotices } from './host'

/**
 * Big Picture: the same games for a TV or a Steam Deck, made for a
 * controller. Focus starts on a game card in the middle of the screen
 * (the last game played, else the first). Everything is on lines one under
 * the other — header, notices, the game's buttons, each shelf —: up / down
 * change line, left / right move along it (see useSpatialNav), and a line
 * keeps its place. The selected card is outlined, enlarged and lit, and the
 * hero always shows its game; A on a card brings focus to its Play button, X
 * opens that game's settings, Start the menu. B goes back one layer (a
 * setting, a window), then to the selected card, and never leaves Big Picture: that is the menu's "Quitter Big Picture", as in
 * Steam.
 *
 * A TV screen (useTvScreen): full screen, the whole UI scaled to the screen.
 */
const router = useRouter()
const route = useRoute()
const root = ref<HTMLElement | null>(null)
// Modules' notices (LauncherUpdate), inside the view so the controller reaches their buttons.
const notices = moduleNotices()
const playButton = ref<HTMLButtonElement | null>(null)
const settingsButton = ref<HTMLButtonElement | null>(null)
const exit = () => router.push('/')

// A screen may send a game back (the store's Play: /bigpicture?game=<id>).
const selectedId = ref<string | undefined>(typeof route.query.game === 'string' ? route.query.game : undefined)
/** The modules' Big Picture screens (the store…), as header buttons. */
const tvSections = computed(() => sections.filter(s => s.tv))
// Its title is read at render time (title below), in the current language.
const placeholder: Game = { id: 'none', title: '', state: 'not-installed' }
const recent = computed(() => games.value.filter(g => g.lastPlayed))
// By id, so the hero follows library refreshes (a game starting, its playtime).
const selected = computed(() =>
  games.value.find(g => g.id === selectedId.value) ?? recent.value[0] ?? games.value[0] ?? placeholder)
const title = computed(() => (selected.value === placeholder ? t('bigpicture.noGame') : selected.value.title))

/** The menu (Start): the launcher's settings, and the only way out of Big Picture. */
const menu = ref<HTMLDialogElement | null>(null)
function toggleMenu() {
  if (menu.value?.open) {
    menu.value.close()
  } else if (!document.querySelector('dialog[open]')) {
    menu.value?.showModal()
  }
}
function settings() {
  menu.value?.close()
  openOptions()
}

const { move, confirm, back, secondary } = useSpatialNav(root, { onBack: () => focusStart(), start: () => startCard() })
const gameSettings = () => selected.value !== placeholder && openOptions(selected.value)
// X: the row's second action in a window, else the selected game's settings.
const { connected } = useGamepad({ move, confirm, back, secondary: () => secondary() || gameSettings(), menu: toggleMenu })

/** Moving onto a card selects its game. */
function onFocusIn(event: FocusEvent) {
  const id = (event.target as HTMLElement).closest<HTMLElement>('[data-game-id]')?.dataset.gameId
  if (id) {
    selectedId.value = id
  }
}

/** A on a card: the hero is that game; its Play button takes the focus. */
async function choose(game: Game) {
  selectedId.value = game.id
  await nextTick()
  ;(playButton.value?.disabled ? settingsButton.value : playButton.value)?.focus()
}

/** The card focus starts on: the selected game in the first shelf, else in the library (a game sent back by the store). */
function startCard(): HTMLElement | null | undefined {
  const id = CSS.escape(selected.value.id)
  return root.value?.querySelector<HTMLElement>(`[data-shelf] [data-game-id="${id}"]`)
    ?? root.value?.querySelector<HTMLElement>(`[data-game-id="${id}"]`)
    ?? root.value?.querySelector<HTMLElement>('[data-shelf] [data-game-id]')
}

function focusStart() {
  const card = startCard()
  card?.focus()
  card?.scrollIntoView({ block: 'nearest', inline: 'center' })
}

/** Until the player moves, follow the game list as it loads: focus the start card once it exists. */
function focusStartIfIdle() {
  if (!root.value?.contains(document.activeElement)) {
    focusStart()
  }
}

const now = ref(new Date())
const clock = computed(() => new Intl.DateTimeFormat(locale.value, { hour: '2-digit', minute: '2-digit' }).format(now.value))
const tick = window.setInterval(() => (now.value = new Date()), 15000)

useTvScreen()
onMounted(async () => {
  await nextTick()
  focusStart()
  // Back from a page a settings window opened (controls): that window again, where it was left.
  if (typeof route.query.settings === 'string') {
    openOptions(games.value.find(g => g.id === route.query.game), route.query.settings)
  }
})
// The list may arrive after the screen (opening Big Picture at start-up).
watch(() => games.value.length, async () => {
  await nextTick()
  focusStartIfIdle()
})
onBeforeUnmount(() => {
  window.clearInterval(tick)
})

defineExpose({ selected, focusStart })
</script>

<template>
  <div ref="root" class="flex h-screen flex-col bg-base-100" @focusin="onFocusIn">
    <header class="flex items-center gap-4 px-10 py-3">
      <span class="font-display text-2xl font-semibold tracking-tight">Any<span class="text-primary">360</span></span>
      <span class="badge ml-4" :class="connected ? 'badge-success badge-soft' : 'badge-ghost'">
        {{ connected ? t('bigpicture.gamepadConnected') : t('bigpicture.keyboardHint') }}
      </span>
      <div class="ml-auto flex items-center gap-2" data-nav-line>
        <span class="mr-4 text-sm text-base-content/70">{{ clock }}</span>
        <button v-for="section in tvSections" :key="section.id" type="button" data-nav class="btn btn-ghost gap-2" :data-section="section.id" @click="router.push(section.tv!)">
          <Store v-if="section.id === 'store'" class="size-5" aria-hidden="true" /> {{ section.label }}
        </button>
        <button type="button" data-nav class="btn btn-ghost gap-2" @click="openOptions()">
          <Settings class="size-5" aria-hidden="true" /> {{ t('bigpicture.settings') }}
        </button>
        <button type="button" data-nav class="btn btn-ghost gap-2" data-menu-button @click="toggleMenu">
          <Menu class="size-5" aria-hidden="true" /> {{ t('bigpicture.menu') }}
        </button>
      </div>
    </header>

    <div v-for="(notice, index) in notices" :key="`notice-${index}`" data-nav-line>
      <component :is="notice" tv />
    </div>

    <section class="relative mx-10 overflow-hidden rounded-box">
      <div class="h-[11rem] w-full">
        <GameCover :id="selected.id" :title="title" :src="selected.heroUrl" :icon="selected.iconUrl" variant="hero" />
      </div>
      <div class="absolute inset-0 flex flex-col justify-end gap-2 bg-linear-to-r from-base-300/90 via-base-300/40 to-transparent px-8 py-5">
        <h1 class="font-display text-3xl font-bold text-white">{{ title }}</h1>
        <div class="flex items-center gap-6 text-sm text-base-content/80">
          <span v-if="selected.playtimeMinutes !== undefined" class="flex items-center gap-2"><Clock class="size-4" /> {{ formatPlaytime(selected.playtimeMinutes) }}</span>
          <span v-if="selected.achievements" class="flex items-center gap-2"><Trophy class="size-4" /> {{ selected.achievements.unlocked }}/{{ selected.achievements.total }}</span>
        </div>
        <div class="flex gap-3" data-nav-line>
          <button
            ref="playButton"
            type="button"
            data-nav
            class="btn btn-primary btn-lg gap-2"
            :disabled="selected.state !== 'installed'"
            @click="launch(selected)"
          >
            <Play class="size-5" aria-hidden="true" /> {{ selected.state === 'running' ? t('bigpicture.running') : t('bigpicture.play') }}
          </button>
          <button
            ref="settingsButton"
            type="button"
            data-nav
            class="btn btn-lg gap-2"
            :disabled="selected === placeholder"
            @click="gameSettings"
          >
            <SlidersHorizontal class="size-5" aria-hidden="true" /> {{ t('bigpicture.gameSettings') }}
          </button>
        </div>
      </div>
    </section>

    <div class="flex flex-1 scroll-pt-14 flex-col gap-6 overflow-y-auto px-10 py-2">
      <div v-if="recent.length" data-shelf>
        <GameShelf :title="t('bigpicture.shelves.resume')" :games="recent" size="lg" tv @open="choose" />
      </div>
      <div :data-shelf="recent.length ? undefined : ''">
        <GameShelf :title="t('bigpicture.shelves.library')" :games="games" size="lg" tv @open="choose" />
      </div>
    </div>

    <ButtonHints :hints="[
      { button: 'A', label: t('bigpicture.hints.select') },
      { button: 'X', label: t('bigpicture.hints.gameSettings') },
      { button: 'Start', label: t('bigpicture.menu') },
      { button: 'B', label: t('bigpicture.hints.back') },
    ]" />

    <dialog ref="menu" class="modal" :aria-label="t('bigpicture.menu')" data-menu>
      <div class="modal-box flex max-w-md flex-col gap-2" >
        <h2 class="mb-2 font-display text-2xl font-semibold">{{ t('bigpicture.menu') }}</h2>
        <button type="button" data-nav class="btn btn-ghost btn-lg justify-start gap-3" @click="settings">
          <Settings class="size-5" aria-hidden="true" /> {{ t('bigpicture.settings') }}
        </button>
        <button type="button" data-nav class="btn btn-ghost btn-lg justify-start gap-3" data-quit @click="exit">
          <LogOut class="size-5" aria-hidden="true" /> {{ t('bigpicture.quit') }}
        </button>
      </div>
    </dialog>
  </div>
</template>
