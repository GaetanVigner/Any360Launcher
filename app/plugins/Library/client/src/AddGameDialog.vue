<script setup lang="ts">
import { ref, watch } from 'vue'
import { FolderPlus, FolderX, Trash2, X } from 'lucide-vue-next'
import { notify } from '@any360/launcher'
import { addFolder, getFolders, removeFolder, type LibraryFolder } from './folders'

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
    notify(result.games.length > 1 ? `${result.games.length} jeux ajoutés.` : `${result.games[0]} ajouté.`, 'success')
    path.value = ''
    error.value = null
    await load()
  } else {
    error.value = result.error ?? 'Ajout impossible.'
  }
}

async function remove(folder: LibraryFolder) {
  const result = await removeFolder(folder.path)
  if (!result.ok) {
    notify(result.error ?? 'Suppression impossible.', 'error')
  }
  await load()
}
</script>

<template>
  <dialog ref="dialog" class="modal" @close="open = false">
    <div class="modal-box flex max-w-2xl flex-col gap-5">
      <header class="flex items-center gap-3">
        <FolderPlus class="size-5 text-primary" aria-hidden="true" />
        <h2 class="font-display text-xl font-semibold">Ajouter un jeu</h2>
        <form method="dialog" class="ml-auto">
          <button class="btn btn-ghost btn-sm btn-square" aria-label="Fermer" data-nav><X class="size-4" /></button>
        </form>
      </header>

      <form class="flex flex-col gap-2" @submit="add">
        <label class="label" for="library-path">Dossier du jeu</label>
        <div class="join w-full">
          <input
            id="library-path"
            v-model="path"
            class="input join-item w-full font-mono text-sm"
            :class="{ 'input-error': error }"
            placeholder="D:\Jeux\Crackdown"
            autocomplete="off"
            data-nav
          />
          <button type="submit" class="btn btn-primary join-item" :disabled="!path.trim() || busy" data-nav>
            <span v-if="busy" class="loading loading-spinner loading-sm" />
            Ajouter
          </button>
        </div>
        <p v-if="error" role="alert" class="text-sm text-error">{{ error }}</p>
        <p v-else class="text-xs text-base-content/60">
          Le dossier d’un jeu Any360 (avec son <code class="text-primary">any360.game.json</code>), un dossier qui en contient plusieurs, ou un manifeste.
        </p>
      </form>

      <section class="flex flex-col gap-2">
        <h3 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">Dossiers de la bibliothèque</h3>
        <ul v-if="folders.length" class="list rounded-box bg-base-200">
          <li v-for="folder in folders" :key="folder.path" class="list-row items-center">
            <FolderX v-if="!folder.exists" class="size-5 text-warning" aria-label="Introuvable" />
            <div class="list-col-grow min-w-0">
              <p class="truncate font-mono text-sm" :title="folder.path">{{ folder.path }}</p>
              <p class="truncate text-xs text-base-content/60">
                {{ folder.exists ? (folder.games.join(', ') || 'Aucun jeu') : 'Dossier introuvable' }}
              </p>
            </div>
            <button
              type="button"
              class="btn btn-ghost btn-sm btn-square"
              :aria-label="`Retirer ${folder.path}`"
              data-nav
              @click="remove(folder)"
            ><Trash2 class="size-4" /></button>
          </li>
        </ul>
        <p v-else class="text-sm text-base-content/60">Aucun dossier ajouté pour l’instant.</p>
      </section>
    </div>
    <form method="dialog" class="modal-backdrop"><button aria-label="Fermer">Fermer</button></form>
  </dialog>
</template>
