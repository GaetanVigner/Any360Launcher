<script setup lang="ts">
import { ref, watch } from 'vue'
import { FolderPlus, FolderX, Trash2, X } from 'lucide-vue-next'
import { notify } from '@any360/launcher'
import { addFolder, getFolders, removeFolder, type LibraryFolder } from './folders'
import { t } from './i18n'

/**
 * "Ajouter un jeu" (Steam's "Add a game" / library folders): the path of a
 * game's folder — the launcher finds its any360.game.json — and the folders
 * already added, each with the games found there and a way to remove it.
 */
const open = defineModel<boolean>('open', { required: true })

const dialog = ref<HTMLDialogElement | null>(null)
const path = ref('')
const error = ref<string | null>(null)
const busy = ref(false)
const folders = ref<LibraryFolder[]>([])

/** The hint's text before and after the manifest's file name (shown as code). */
const hint = () => t('library.add.hint', { file: '\u0000' }).split('\u0000')

async function load() {
  try {
    folders.value = await getFolders()
  } catch {
    folders.value = []
  }
}

watch(open, value => {
  if (value) {
    path.value = ''
    error.value = null
    dialog.value?.showModal()
    load()
  } else {
    dialog.value?.close()
  }
}, { flush: 'post' })

// No `.prevent` modifier: module bundles get vue through the host's shim,
// which (NetVue client 0.10) does not re-export withModifiers.
async function add(event?: Event) {
  event?.preventDefault()
  if (!path.value.trim() || busy.value) {
    return
  }

  busy.value = true
  const result = await addFolder(path.value)
  busy.value = false
  if (result.ok) {
    notify(result.games.length > 1
      ? t('library.add.addedMany', { count: result.games.length })
      : t('library.add.addedOne', { title: result.games[0] ?? '' }), 'success')
    path.value = ''
    error.value = null
    await load()
  } else {
    error.value = result.error ?? t('library.add.addFailed')
  }
}

async function remove(folder: LibraryFolder) {
  const result = await removeFolder(folder.path)
  if (!result.ok) {
    notify(result.error ?? t('library.add.removeFailed'), 'error')
  }
  await load()
}
</script>

<template>
  <dialog ref="dialog" class="modal" @close="open = false">
    <div class="modal-box flex max-w-2xl flex-col gap-5">
      <header class="flex items-center gap-3">
        <FolderPlus class="size-5 text-primary" aria-hidden="true" />
        <h2 class="font-display text-xl font-semibold">{{ t('library.add.title') }}</h2>
        <form method="dialog" class="ml-auto">
          <button class="btn btn-ghost btn-sm btn-square" :aria-label="t('library.add.close')" data-nav><X class="size-4" /></button>
        </form>
      </header>

      <form class="flex flex-col gap-2" @submit="add">
        <label class="label" for="library-path">{{ t('library.add.pathLabel') }}</label>
        <div class="join w-full">
          <input
            id="library-path"
            v-model="path"
            class="input join-item w-full font-mono text-sm"
            :class="{ 'input-error': error }"
            :placeholder="t('library.add.pathPlaceholder')"
            autocomplete="off"
            data-nav
          />
          <button type="submit" class="btn btn-primary join-item" :disabled="!path.trim() || busy" data-nav>
            <span v-if="busy" class="loading loading-spinner loading-sm" />
            {{ t('library.add.submit') }}
          </button>
        </div>
        <p v-if="error" role="alert" class="text-sm text-error">{{ error }}</p>
        <p v-else class="text-xs text-base-content/60">
          {{ hint()[0] }}<code class="text-primary">any360.game.json</code>{{ hint()[1] }}
        </p>
      </form>

      <section class="flex flex-col gap-2">
        <h3 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">{{ t('library.add.foldersTitle') }}</h3>
        <ul v-if="folders.length" class="list rounded-box bg-base-200">
          <li v-for="folder in folders" :key="folder.path" class="list-row items-center">
            <FolderX v-if="!folder.exists" class="size-5 text-warning" :aria-label="t('library.add.missing')" />
            <div class="list-col-grow min-w-0">
              <p class="truncate font-mono text-sm" :title="folder.path">{{ folder.path }}</p>
              <p class="truncate text-xs text-base-content/60">
                {{ folder.exists ? (folder.games.join(', ') || t('library.add.noGames')) : t('library.add.folderMissing') }}
              </p>
            </div>
            <button
              type="button"
              class="btn btn-ghost btn-sm btn-square"
              :aria-label="t('library.add.remove', { path: folder.path })"
              data-nav
              @click="remove(folder)"
            ><Trash2 class="size-4" /></button>
          </li>
        </ul>
        <p v-else class="text-sm text-base-content/60">{{ t('library.add.noFolders') }}</p>
      </section>
    </div>
    <form method="dialog" class="modal-backdrop"><button :aria-label="t('library.add.close')">{{ t('library.add.close') }}</button></form>
  </dialog>
</template>
