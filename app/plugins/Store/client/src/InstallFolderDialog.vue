<script setup lang="ts">
import { nextTick, ref, watch } from 'vue'
import { FolderPlus, HardDrive, Trash2, X } from 'lucide-vue-next'
import { formatNumber } from '@any360/ui'
import { notify } from '@any360/launcher'
import { addFolder, getFolders, removeFolder, type InstallFolder } from './store'
import { t } from './i18n'

/**
 * Where a game installs (Steam's "choose the install location"): the install folders, the default one selected
 * (next to the launcher at first), each with its free space and games; "New folder…" opens the system's folder
 * dialog. Confirming emits the chosen folder, which becomes the default.
 */
const props = defineProps<{ title: string; moving?: boolean; tv?: boolean }>()
const open = defineModel<boolean>('open', { required: true })
const emit = defineEmits<{ choose: [folder: string] }>()

const dialog = ref<HTMLDialogElement | null>(null)
const folders = ref<InstallFolder[]>([])
const selected = ref<string | null>(null)
const busy = ref(false)

async function load(select?: string | null) {
  try {
    folders.value = await getFolders()
  } catch {
    folders.value = []
  }
  selected.value = select ?? folders.value.find(f => f.isDefault)?.path ?? folders.value[0]?.path ?? null
  if (props.tv) {
    // The controller starts on the chosen folder, once the list is there.
    await nextTick()
    dialog.value?.querySelector<HTMLInputElement>('input:checked')?.closest<HTMLElement>('[data-nav-row]')?.focus()
  }
}

watch(open, value => {
  if (value) {
    dialog.value?.showModal()
    load()
  } else {
    dialog.value?.close()
  }
})

async function create() {
  busy.value = true
  try {
    const result = await addFolder()
    folders.value = result.folders
    if (result.folder) selected.value = result.folder
    if (result.error) notify(result.error, 'error')
  } finally {
    busy.value = false
  }
}

async function forget(folder: InstallFolder) {
  const result = await removeFolder(folder.path)
  if (result.error) notify(result.error, 'error')
  await load(selected.value === folder.path ? null : selected.value)
}

function confirm() {
  if (!selected.value) return
  emit('choose', selected.value)
  open.value = false
}

const free = (folder: InstallFolder) =>
  folder.freeBytes == null
    ? null
    : t('store.folders.free', { size: formatNumber(folder.freeBytes / 1e9, { style: 'unit', unit: 'gigabyte', maximumFractionDigits: 1 }) })

const kindLabel = (folder: InstallFolder) => t(`store.folders.kind.${folder.kind}`)
</script>

<template>
  <dialog ref="dialog" class="modal" @close="open = false">
    <div class="modal-box flex max-w-2xl flex-col gap-5">
      <header class="flex items-center gap-3">
        <HardDrive class="size-5 text-primary" aria-hidden="true" />
        <h2 class="min-w-0 flex-1 truncate font-display text-xl font-semibold">{{ t('store.folders.title', { title: props.title }) }}</h2>
        <form method="dialog">
          <button class="btn btn-ghost btn-sm btn-square" :aria-label="t('store.actions.cancel')"><X class="size-4" /></button>
        </form>
      </header>

      <p class="text-sm text-base-content/70">{{ props.moving ? t('store.folders.moveHint') : t('store.folders.hint') }}</p>

      <ul class="list rounded-box bg-base-200" role="radiogroup" :aria-label="t('store.folders.listLabel')">
        <li v-for="folder in folders" :key="folder.path" class="list-row items-center" data-nav-row tabindex="-1">
          <label class="list-col-grow flex min-w-0 cursor-pointer items-center gap-3">
            <input
              v-model="selected"
              type="radio"
              name="install-folder"
              class="radio radio-primary radio-sm"
              :value="folder.path"
              data-nav
              data-nav-primary
            />
            <span class="min-w-0">
              <span class="block truncate font-mono text-sm" :title="folder.path">{{ folder.path }}</span>
              <span class="block truncate text-xs text-base-content/60">
                {{ [kindLabel(folder), free(folder), folder.games.length ? t('store.folders.games', { count: folder.games.length }) : null].filter(Boolean).join(' · ') }}
              </span>
            </span>
          </label>
          <button
            v-if="folder.kind === 'user' && !folder.games.length"
            type="button"
            class="btn btn-ghost btn-sm btn-square"
            :aria-label="t('store.folders.remove', { path: folder.path })"
            data-nav-secondary
            @click="forget(folder)"
          ><Trash2 class="size-4" /></button>
        </li>
      </ul>

      <!-- In Big Picture, one under the other. -->
      <footer class="flex gap-2" :class="tv ? 'flex-col items-stretch' : 'flex-wrap items-center'">
        <button type="button" class="btn btn-ghost btn-sm gap-2" :disabled="busy" data-nav @click="create">
          <span v-if="busy" class="loading loading-spinner loading-sm" />
          <FolderPlus v-else class="size-4" aria-hidden="true" /> {{ t('store.folders.create') }}
        </button>
        <form method="dialog" :class="tv ? 'order-last' : 'ml-auto'">
          <button class="btn btn-ghost btn-sm" :class="{ 'w-full': tv }" data-nav>{{ t('store.actions.cancel') }}</button>
        </form>
        <button type="button" class="btn btn-primary btn-sm" :disabled="!selected" data-nav @click="confirm">
          {{ props.moving ? t('store.folders.confirmMove') : t('store.folders.confirm') }}
        </button>
      </footer>
    </div>
    <form method="dialog" class="modal-backdrop"><button :aria-label="t('store.actions.cancel')">{{ t('store.actions.cancel') }}</button></form>
  </dialog>
</template>
