<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { Disc3, Download, ExternalLink, Play, X } from 'lucide-vue-next'
import { GameCover, ReleaseBadge } from '@any360/ui'
import { notify, refresh } from '@any360/launcher'
import {
  activate, cancel, getCatalog, getJobs, install, jobPercent, jobText, pickDisc, stateLabel,
  type Job, type StoreCatalog, type StoreTitle,
} from './store'
import { t } from './i18n'
import InstallFolderDialog from './InstallFolderDialog.vue'

/**
 * The store: every Any360 port of the catalog. A title goes through two
 * steps, both from here: download the port (its latest GitHub release),
 * then activate it with the player's own disc (.iso or extracted folder),
 * which the launcher checks and copies. Then it is in the library.
 * A new install asks where (InstallFolderDialog: next to the launcher by
 * default); activating a port downloaded before asks again and moves it.
 */
/** tv: inside Big Picture's store screen (StoreScreen): Play goes back to Big Picture with that game. */
const props = defineProps<{ tv?: boolean }>()
const router = useRouter()
const play = (title: StoreTitle) =>
  props.tv ? router.push({ path: '/bigpicture', query: { game: title.id } }) : router.push({ name: 'game', params: { id: title.id } })
const catalog = ref<StoreCatalog | null>(null)
const loading = ref(true)
const jobs = ref<Record<string, Job>>({})
let timer: number | undefined

async function load() {
  try {
    catalog.value = await getCatalog()
    jobs.value = Object.fromEntries(catalog.value.titles.filter(t => t.job).map(t => [t.id, t.job!]))
  } catch (e) {
    catalog.value = { titles: [], problem: t('store.unreachable', { error: (e as Error).message }), source: '' }
  } finally {
    loading.value = false
  }
  watchJobs()
}

/** While a job runs, its progress is polled; when it ends, the catalog and the library are reloaded. */
function watchJobs() {
  window.clearTimeout(timer)
  if (!Object.values(jobs.value).some(j => j.status === 'running')) {
    return
  }
  timer = window.setTimeout(async () => {
    const previous = jobs.value
    const list = await getJobs().catch(() => [] as Job[])
    jobs.value = Object.fromEntries(list.map(j => [j.titleId, j]))
    const finished = list.filter(j => previous[j.titleId]?.status === 'running' && j.status !== 'running')
    for (const job of finished) {
      notify(job.message ?? (job.status === 'done' ? t('store.job.done') : t('store.job.failed')), job.status === 'done' ? 'success' : job.status === 'error' ? 'error' : 'info')
    }
    if (finished.length) {
      await Promise.all([load(), refresh()])
    } else {
      watchJobs()
    }
  }, 700)
}

async function start(action: Promise<{ ok: boolean; error?: string | null }>) {
  const result = await action
  if (!result.ok) {
    notify(result.error ?? t('store.job.impossible'), 'error')
  }
  await load()
}

/** The title whose install folder is being chosen, and what follows the choice. */
const choosing = ref<{ title: StoreTitle; moving: boolean; then: (folder: string) => Promise<void> } | null>(null)
const choosingOpen = ref(false)

function chooseFolder(title: StoreTitle, moving: boolean, then: (folder: string) => Promise<void>) {
  choosing.value = { title, moving, then }
  choosingOpen.value = true
}

/** A new install asks where; a game already on disk (its port missing) downloads where it is. */
function download(title: StoreTitle) {
  if (title.state === 'needs-build') return start(install(title.id))
  chooseFolder(title, false, folder => start(install(title.id, folder)))
}

async function discThenActivate(title: StoreTitle, folder?: string) {
  const path = await pickDisc()
  if (path) {
    await start(activate(title.id, path, folder))
  }
}

/** First activation: where the game goes (the downloaded port moves there), then the disc. Changing the disc: where it is. */
function useDisc(title: StoreTitle) {
  if (title.state === 'needs-disc') {
    chooseFolder(title, true, folder => discThenActivate(title, folder))
  } else {
    discThenActivate(title)
  }
}

const running = (title: StoreTitle) => jobs.value[title.id]?.status === 'running'
const lastError = (title: StoreTitle) => {
  const job = jobs.value[title.id]
  return job && job.status === 'error' ? job.message : null
}
const empty = computed(() => !loading.value && (catalog.value?.titles.length ?? 0) === 0)

onMounted(load)
onBeforeUnmount(() => window.clearTimeout(timer))
</script>

<template>
  <main class="flex h-full flex-col gap-6 overflow-y-auto p-6">
    <header class="flex flex-wrap items-end gap-4">
      <div>
        <h1 class="font-display text-2xl font-semibold">{{ t('store.title') }}</h1>
        <p class="text-sm text-base-content/70">
          {{ t('store.intro') }}
        </p>
      </div>
    </header>

    <div v-if="catalog?.problem" role="alert" class="alert alert-warning alert-soft">{{ catalog.problem }}</div>

    <div v-if="loading" class="grid grid-cols-[repeat(auto-fill,minmax(18rem,1fr))] gap-5">
      <div v-for="i in 4" :key="i" class="skeleton h-44 w-full" />
    </div>

    <p v-else-if="empty" class="text-base-content/60">{{ t('store.empty') }}</p>

    <div v-else class="grid gap-5" :class="tv ? 'grid-cols-1' : 'grid-cols-[repeat(auto-fill,minmax(19rem,1fr))]'">
      <article
        v-for="title in catalog!.titles" :key="title.id" class="card overflow-hidden bg-base-200 shadow-sm" :class="{ 'card-side': tv }"
        :data-nav-row="tv ? 'enter' : undefined" :tabindex="tv ? -1 : undefined"
      >
        <figure class="bg-base-300" :class="tv ? 'w-96 shrink-0' : 'aspect-[3.1/1] w-full'">
          <GameCover :id="title.id" :title="title.title" :src="title.heroUrl ?? undefined" variant="hero" />
        </figure>
        <div class="card-body min-w-0 gap-2 p-4">
          <div class="flex items-start gap-3">
            <img v-if="title.coverUrl" :src="title.coverUrl" alt="" class="aspect-[2/3] w-16 shrink-0 rounded-box shadow-lg ring-2 ring-base-200" :class="{ '-mt-12': !tv }" />
            <div class="min-w-0 flex-1">
              <div class="flex items-center gap-2">
                <h2 class="card-title min-w-0 flex-1 truncate text-base" :title="title.title">{{ title.title }}</h2>
                <ReleaseBadge :state="title.releaseState" />
                <span class="badge badge-sm shrink-0" :class="stateLabel(title.state).kind">{{ stateLabel(title.state).badge }}</span>
              </div>
              <a :href="`https://github.com/${title.repo}`" target="_blank" rel="noreferrer" class="link link-hover flex items-center gap-1 text-xs text-base-content/60">
                <span class="truncate">{{ title.repo }}</span> <ExternalLink class="size-3 shrink-0" aria-hidden="true" />
              </a>
            </div>
          </div>
          <p class="line-clamp-2 min-h-[2lh] text-sm text-base-content/70">{{ title.description }}</p>

          <div v-if="running(title)" class="mt-auto flex flex-col gap-1">
            <p class="truncate text-xs">{{ jobText(jobs[title.id]!) }}</p>
            <div class="flex items-center gap-2">
              <progress class="progress progress-primary" :value="jobPercent(jobs[title.id]!)" max="100" />
              <button type="button" class="btn btn-ghost btn-xs btn-square" data-nav :aria-label="t('store.actions.cancel')" @click="start(cancel(title.id))">
                <X class="size-4" />
              </button>
            </div>
          </div>

          <template v-else>
            <p v-if="lastError(title)" role="alert" class="text-xs text-error">{{ lastError(title) }}</p>
            <div class="card-actions mt-auto items-center justify-end">
              <span v-if="title.state === 'installed' && title.version" class="mr-auto text-xs text-base-content/60">{{ title.version }}</span>
              <button
                v-if="title.state === 'available' || title.state === 'needs-build'"
                type="button" class="btn btn-primary btn-sm gap-2" data-nav @click="download(title)"
              ><Download class="size-4" aria-hidden="true" /> {{ t('store.actions.download') }}</button>
              <button
                v-if="title.state === 'needs-disc'"
                type="button" class="btn btn-primary btn-sm gap-2" data-nav @click="useDisc(title)"
              ><Disc3 class="size-4" aria-hidden="true" /> {{ t('store.actions.activate') }}</button>
              <template v-if="title.state === 'installed'">
                <button type="button" class="btn btn-ghost btn-sm" data-nav @click="useDisc(title)">{{ t('store.actions.changeDisc') }}</button>
                <button type="button" class="btn btn-primary btn-sm gap-2" data-nav @click="play(title)">
                  <Play class="size-4" aria-hidden="true" /> {{ t('store.actions.play') }}
                </button>
              </template>
            </div>
          </template>
        </div>
      </article>
    </div>

    <InstallFolderDialog
      v-model:open="choosingOpen"
      :title="choosing?.title.title ?? ''"
      :moving="choosing?.moving"
      :tv="tv"
      @choose="folder => choosing?.then(folder)"
    />
  </main>
</template>
