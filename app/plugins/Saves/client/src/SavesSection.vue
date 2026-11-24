<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { Camera, CloudUpload, History, RotateCcw } from 'lucide-vue-next'
import { relativeDate, type Game } from '@any360/ui'
import { notify, openOptions } from '@any360/launcher'
import { formatSize, getState, restore, snapshotNow, syncBadge, syncNow, type SaveState, type Snapshot } from './saves'
import { t } from './i18n'

/**
 * A game page's "Sauvegardes": where its saves are, whether they are synced
 * (and where to), and the snapshots the launcher took — each one restorable.
 * Hidden for a game whose manifest declares no save folder.
 */
const props = defineProps<{ game: Game }>()
const state = ref<SaveState | null>(null)
const busy = ref(false)

async function load() {
  try {
    state.value = await getState(props.game.id)
  } catch {
    state.value = null
  }
}

watch(() => props.game.id, () => {
  state.value = null
  load()
}, { immediate: true })

const badge = computed(() => syncBadge(state.value?.sync.lastStatus))

async function run(action: () => Promise<{ ok: boolean; message: string }>) {
  busy.value = true
  const result = await action()
  busy.value = false
  notify(result.message, result.ok ? 'success' : 'error')
  await load()
}

const take = () => run(() => snapshotNow(props.game.id))
const sync = () => run(() => syncNow(props.game.id))
const put = (snapshot: Snapshot) => run(() => restore(props.game.id, snapshot.name))
</script>

<template>
  <section v-if="state?.tracked" class="flex flex-col gap-3">
    <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">{{ t('saves.section.title') }}</h2>
    <div class="card bg-base-200">
      <div class="card-body gap-4">
        <div class="flex flex-wrap items-center gap-3">
          <span class="badge" :class="badge.kind">{{ badge.label }}</span>
          <span v-if="state.sync.lastSync" class="text-xs text-base-content/60">{{ relativeDate(state.sync.lastSync) }}</span>
          <div class="ml-auto flex gap-2">
            <button type="button" class="btn btn-sm gap-2" data-nav :disabled="busy" @click="take">
              <Camera class="size-4" aria-hidden="true" /> {{ t('saves.section.snapshot') }}
            </button>
            <button v-if="state.syncFolder" type="button" class="btn btn-sm btn-primary gap-2" data-nav :disabled="busy" @click="sync">
              <CloudUpload class="size-4" aria-hidden="true" /> {{ t('saves.section.sync') }}
            </button>
            <button v-else type="button" class="btn btn-sm gap-2" data-nav @click="openOptions()">
              <CloudUpload class="size-4" aria-hidden="true" /> {{ t('saves.section.enableSync') }}
            </button>
          </div>
        </div>
        <p v-if="state.sync.lastStatus === 'conflict' || state.sync.lastStatus === 'error'" role="alert" class="alert alert-soft" :class="state.sync.lastStatus === 'error' ? 'alert-error' : 'alert-warning'">
          {{ state.sync.lastMessage }}
        </p>
        <dl class="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-xs">
          <dt class="text-base-content/60">{{ t('saves.section.gameFolder') }}</dt>
          <dd class="truncate font-mono" :title="state.folder ?? ''">{{ state.folder }}</dd>
          <dt class="text-base-content/60">{{ t('saves.section.syncedWith') }}</dt>
          <dd class="truncate font-mono" :title="state.syncFolder ?? ''">{{ state.syncFolder ?? t('saves.section.noSyncFolder') }}</dd>
        </dl>

        <div class="flex flex-col gap-2">
          <h3 class="flex items-center gap-2 text-xs font-semibold uppercase tracking-wider text-base-content/60">
            <History class="size-3.5" aria-hidden="true" /> {{ t('saves.section.snapshots', { count: state.snapshots.length }) }}
          </h3>
          <ul v-if="state.snapshots.length" class="list rounded-box bg-base-100">
            <li v-for="snapshot in state.snapshots" :key="snapshot.name" class="list-row items-center py-2">
              <div class="list-col-grow">
                <p class="text-sm">{{ relativeDate(snapshot.date) }} <span class="text-base-content/60">· {{ snapshot.reason }}</span></p>
                <p class="text-xs text-base-content/50">{{ formatSize(snapshot.size) }}</p>
              </div>
              <button
                type="button"
                class="btn btn-ghost btn-sm gap-2"
                data-nav
                :disabled="busy || game.state === 'running'"
                :aria-label="t('saves.section.restoreLabel', { name: snapshot.name })"
                @click="put(snapshot)"
              ><RotateCcw class="size-4" aria-hidden="true" /> {{ t('saves.section.restore') }}</button>
            </li>
          </ul>
          <p v-else class="text-sm text-base-content/60">{{ t('saves.section.noSnapshots') }}</p>
        </div>
      </div>
    </div>
  </section>
</template>
