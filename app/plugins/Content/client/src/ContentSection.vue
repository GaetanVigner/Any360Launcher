<script setup lang="ts">
import { ref, watch } from 'vue'
import { PackagePlus, Puzzle, Trash2, X } from 'lucide-vue-next'
import type { Game } from '@any360/ui'
import { jobPercent, jobText, notify, refresh, type Job } from '@any360/launcher'
import { t } from './i18n'
import { cancel, followJob, getContent, getJob, install, pickPackage, remove, sizeText, type ContentList, type Pack } from './content'

/**
 * A game page's "Downloadable content": the add-on packs installed for the game and the ones its manifest knows,
 * "Add from a file…" (the player's own STFS package: checked, then installed in the background with its progress),
 * and Remove for an installed pack (after a confirmation). Nothing changes while the game runs. Hidden for a game
 * the module cannot serve (no user data folder or no title ID) unless its manifest lists packs, then it says why.
 */
const props = defineProps<{ game: Game & { dlc?: number } }>()
const content = ref<ContentList | null>(null)
const job = ref<Job | null>(null)
const confirming = ref<string | null>(null)
const busy = ref(false)

async function load(id: string) {
  try {
    content.value = await getContent(id)
  } catch {
    content.value = null
  }
}

async function follow(id: string) {
  const last = await followJob(id, state => (job.value = state))
  if (last && props.game.id === id) {
    if (last.status === 'done') notify(last.message ?? t('content.done'), 'success')
    else if (last.status === 'error') notify(last.message ?? t('content.failed'), 'error')
    job.value = null
    await load(id)
    await refresh()
  }
}

watch(() => [props.game.id, props.game.state, props.game.dlc] as const, async ([id], previous) => {
  if (previous?.[0] !== id) {
    content.value = null
    job.value = null
    confirming.value = null
  }
  await load(id)
  // An install started before the page opened (or before it was left) is followed again.
  const running = await getJob(id).catch(() => null)
  if (running?.status === 'running' && !job.value) void follow(id)
}, { immediate: true })

async function add() {
  if (busy.value) return
  busy.value = true
  try {
    const path = await pickPackage()
    if (!path) return
    const result = await install(props.game.id, path)
    if (!result.ok) {
      notify(result.error ?? t('content.failed'), 'error')
      return
    }
    void follow(props.game.id)
  } finally {
    busy.value = false
  }
}

async function confirmRemove(pack: Pack) {
  confirming.value = null
  const result = await remove(props.game.id, pack.contentId)
  if (result.ok) notify(t('content.removed', { name: pack.name }), 'success')
  else notify(result.error ?? t('content.failed'), 'error')
  await load(props.game.id)
  await refresh()
}

function status(pack: Pack): string {
  if (pack.installed) return t('content.installed', { size: sizeText(pack.bytes) })
  if (pack.requiresTitleUpdate) return t('content.needsTitleUpdate')
  return t('content.notInstalled')
}
</script>

<template>
  <section v-if="content && (content.supported || content.packs.length)" class="flex flex-col gap-3" data-content>
    <div class="flex items-center gap-2">
      <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">{{ t('content.title') }}</h2>
      <span v-if="content.packs.some(p => p.installed)" class="badge badge-ghost badge-sm">
        {{ content.packs.filter(p => p.installed).length }}
      </span>
      <button
        v-if="content.supported"
        type="button"
        data-nav
        class="btn btn-ghost btn-xs ml-auto gap-1"
        :disabled="busy || !!job || content.running"
        :title="content.running ? t('content.running') : undefined"
        @click="add"
      >
        <PackagePlus class="size-3.5" aria-hidden="true" /> {{ t('content.add') }}
      </button>
    </div>

    <p v-if="!content.supported && content.reason" class="text-sm text-base-content/60">{{ content.reason }}</p>

    <div v-if="job" class="card bg-base-200" data-content-job>
      <div class="card-body gap-2 py-3 text-sm">
        <div class="flex items-center gap-2">
          <span class="truncate">{{ jobText(job) }}</span>
          <button type="button" data-nav class="btn btn-ghost btn-xs ml-auto gap-1" @click="cancel(game.id)">
            <X class="size-3.5" aria-hidden="true" /> {{ t('content.cancel') }}
          </button>
        </div>
        <progress class="progress progress-primary w-full" :value="jobPercent(job)" max="100" />
      </div>
    </div>

    <div v-if="!content.packs.length && content.supported" class="card bg-base-200">
      <div class="card-body flex-row items-center gap-3 py-4 text-sm text-base-content/70">
        <Puzzle class="size-5 shrink-0" aria-hidden="true" />
        <p>{{ t('content.empty') }}</p>
      </div>
    </div>

    <ul v-else-if="content.packs.length" class="flex flex-col divide-y divide-base-300 rounded-box bg-base-200">
      <li v-for="pack in content.packs" :key="pack.contentId" class="flex items-center gap-3 px-4 py-3" :data-pack="pack.contentId">
        <Puzzle class="size-5 shrink-0" :class="pack.installed ? 'text-primary' : 'text-base-content/40'" aria-hidden="true" />
        <div class="min-w-0 flex-1">
          <p class="truncate font-medium" :class="{ 'text-base-content/60': !pack.installed }">{{ pack.name }}</p>
          <p class="text-xs text-base-content/60">{{ status(pack) }}</p>
        </div>
        <template v-if="pack.installed">
          <template v-if="confirming === pack.contentId">
            <span class="text-xs">{{ t('content.confirmRemove') }}</span>
            <button type="button" data-nav class="btn btn-error btn-xs" @click="confirmRemove(pack)">{{ t('content.remove') }}</button>
            <button type="button" data-nav class="btn btn-ghost btn-xs" @click="confirming = null">{{ t('content.keep') }}</button>
          </template>
          <button
            v-else
            type="button"
            data-nav
            class="btn btn-ghost btn-xs btn-square"
            :disabled="!!job || content.running"
            :aria-label="t('content.removeNamed', { name: pack.name })"
            :title="t('content.removeNamed', { name: pack.name })"
            @click="confirming = pack.contentId"
          >
            <Trash2 class="size-4" aria-hidden="true" />
          </button>
        </template>
      </li>
    </ul>

    <p v-if="content.running" class="text-xs text-base-content/60">{{ t('content.running') }}</p>
  </section>
</template>
