<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { Camera, ChevronLeft, ChevronRight, FolderOpen, X } from 'lucide-vue-next'
import type { Game } from '@any360/ui'
import { notify } from '@any360/launcher'
import { t } from './i18n'
import { getScreenshots, openFolder, PREVIEW, step, takenLabel, type Screenshot } from './screenshots'

/**
 * A game page's "Screenshots": the screenshots the player took in that game (Any360's F5), newest first, as
 * thumbnails; one opens in a viewer (previous / next with the arrows or the buttons, Escape closes). Read again when
 * the game's state changes (a session that ended may have added some). Without screenshots, a hint says how to take
 * one; hidden for a game with no user data folder.
 */
const props = defineProps<{ game: Game & { screenshots?: number } }>()
const shots = ref<Screenshot[]>([])
const folder = ref<string | null>(null)
const loaded = ref(false)
const all = ref(false)
const open = ref<number | null>(null)

watch(() => [props.game.id, props.game.state, props.game.screenshots] as const, async ([id], previous) => {
  if (previous?.[0] !== id) {
    loaded.value = false
    all.value = false
    open.value = null
  }
  try {
    const list = await getScreenshots(id)
    shots.value = list.items
    folder.value = list.folder ?? null
  } catch {
    shots.value = []
    folder.value = null
  }
  loaded.value = true
}, { immediate: true })

const shown = computed(() => (all.value ? shots.value : shots.value.slice(0, PREVIEW)))
const current = computed(() => (open.value === null ? null : shots.value[open.value] ?? null))

function move(delta: number) {
  if (open.value !== null) open.value = step(open.value, delta, shots.value.length)
}

function onKey(event: KeyboardEvent) {
  if (open.value === null) return
  if (event.key === 'ArrowRight') move(1)
  else if (event.key === 'ArrowLeft') move(-1)
  else if (event.key === 'Escape') open.value = null
  else return
  event.preventDefault()
}
watch(open, value => {
  if (value === null) window.removeEventListener('keydown', onKey)
  else window.addEventListener('keydown', onKey)
})
onBeforeUnmount(() => window.removeEventListener('keydown', onKey))

/** The empty hint around its key cap: the text before and after {key}. */
const emptyHint = computed(() => t('screenshots.empty').split('{key}'))

async function reveal() {
  const error = await openFolder(props.game.id)
  if (error) notify(error, 'error')
}
</script>

<template>
  <section v-if="loaded && folder" class="flex flex-col gap-3" data-screenshots>
    <div class="flex items-center gap-2">
      <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">{{ t('screenshots.title') }}</h2>
      <span v-if="shots.length" class="badge badge-ghost badge-sm">{{ shots.length }}</span>
      <button type="button" data-nav class="btn btn-ghost btn-xs ml-auto gap-1" @click="reveal">
        <FolderOpen class="size-3.5" aria-hidden="true" /> {{ t('screenshots.openFolder') }}
      </button>
    </div>

    <div v-if="!shots.length" class="card bg-base-200">
      <div class="card-body flex-row items-center gap-3 py-4 text-sm text-base-content/70">
        <Camera class="size-5 shrink-0" aria-hidden="true" />
        <p>{{ emptyHint[0] }}<kbd class="kbd kbd-sm">F5</kbd>{{ emptyHint[1] }}</p>
      </div>
    </div>

    <template v-else>
      <ul class="grid grid-cols-2 gap-2 sm:grid-cols-3 2xl:grid-cols-4">
        <li v-for="(shot, index) in shown" :key="shot.url">
          <button
            type="button"
            data-nav
            class="group block w-full overflow-hidden rounded-box bg-base-300 focus-visible:outline-2 focus-visible:outline-primary"
            :aria-label="t('screenshots.view', { name: shot.name })"
            @click="open = index"
          >
            <img
              :src="shot.url"
              :alt="shot.name"
              loading="lazy"
              decoding="async"
              class="aspect-video w-full object-cover transition-transform group-hover:scale-105"
            />
          </button>
        </li>
      </ul>
      <button v-if="shots.length > PREVIEW && !all" type="button" data-nav class="btn btn-ghost btn-sm self-start" @click="all = true">
        {{ t('screenshots.showAll', { count: shots.length }) }}
      </button>
    </template>

    <!-- At the page's root: above the launcher's bar, out of the game page's scrolling. -->
    <Teleport to="body">
    <div
      v-if="current"
      class="fixed inset-0 z-[100] flex flex-col bg-black"
      role="dialog"
      aria-modal="true"
      :aria-label="current.name"
      @click.self="open = null"
    >
      <div class="flex items-center gap-3 px-4 py-3 text-sm text-white/80">
        <span class="font-medium text-white">{{ current.name }}</span>
        <span>{{ takenLabel(current) }}</span>
        <span class="ml-auto">{{ t('screenshots.viewer.position', { index: (open ?? 0) + 1, total: shots.length }) }}</span>
        <button type="button" data-nav class="btn btn-ghost btn-sm btn-square text-white" :aria-label="t('screenshots.viewer.close')" @click="open = null">
          <X class="size-5" />
        </button>
      </div>
      <div class="relative flex min-h-0 flex-1 items-center justify-center px-14 pb-6" @click.self="open = null">
        <button
          v-if="shots.length > 1"
          type="button"
          data-nav
          class="btn btn-circle btn-ghost absolute left-3 text-white"
          :aria-label="t('screenshots.viewer.previous')"
          @click="move(-1)"
        ><ChevronLeft class="size-6" /></button>
        <img :src="current.url" :alt="current.name" class="max-h-full max-w-full object-contain shadow-2xl" />
        <button
          v-if="shots.length > 1"
          type="button"
          data-nav
          class="btn btn-circle btn-ghost absolute right-3 text-white"
          :aria-label="t('screenshots.viewer.next')"
          @click="move(1)"
        ><ChevronRight class="size-6" /></button>
      </div>
    </div>
    </Teleport>
  </section>
</template>
