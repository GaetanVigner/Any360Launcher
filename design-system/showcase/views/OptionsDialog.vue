<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { Gamepad2, HardDrive, LayoutDashboard, Monitor, Rocket, X } from 'lucide-vue-next'
import { KeyBindingTable, OptionRow, SaveProviderList, type Game, type SaveProviderId } from '@any360/ui'
import { bindings, providers } from '../data'
import { globalOptions, overridesFor, type VideoOptions } from '../options'

/**
 * Options, as a window over the current screen (Steam's Settings / game
 * Properties). Opened from the title bar's gear for the global options, or
 * from a game page's gear for that game — same categories, but every row
 * says whether the value is the global one or this game's own.
 */
const props = defineProps<{ game?: Game }>()
const open = defineModel<boolean>('open', { required: true })

const dialog = ref<HTMLDialogElement | null>(null)
watch(open, value => (value ? dialog.value?.showModal() : dialog.value?.close()), { flush: 'post' })

type CategoryId = 'video' | 'controls' | 'saves' | 'interface' | 'launch'
const allCategories = [
  { id: 'video', label: 'Vidéo', icon: Monitor, global: true, game: true },
  { id: 'controls', label: 'Contrôles', icon: Gamepad2, global: true, game: true },
  { id: 'launch', label: 'Lancement', icon: Rocket, global: false, game: true },
  { id: 'saves', label: 'Sauvegardes', icon: HardDrive, global: true, game: false },
  { id: 'interface', label: 'Interface', icon: LayoutDashboard, global: true, game: false },
] as const

const scope = computed(() => (props.game ? 'game' : 'global'))
const categories = computed(() => allCategories.filter(c => (props.game ? c.game : c.global)))
const category = ref<CategoryId>('video')
watch(() => props.game, () => (category.value = 'video'))

const game = computed(() => (props.game ? overridesFor(props.game.id) : undefined))

/** The value in effect: this game's override, else the global value. */
function video<K extends keyof VideoOptions>(key: K): VideoOptions[K] {
  return game.value?.video[key] ?? globalOptions.video[key]
}

function setVideo<K extends keyof VideoOptions>(key: K, value: VideoOptions[K]) {
  if (game.value) {
    game.value.video[key] = value
  } else {
    globalOptions.video[key] = value
  }
}

function isOverridden(key: keyof VideoOptions) {
  return game.value?.video[key] !== undefined
}

function reset(key: keyof VideoOptions) {
  if (game.value) {
    delete game.value.video[key]
  }
}

const overriddenCount = computed(() =>
  game.value ? Object.keys(game.value.video).length + (game.value.controlsProfile ? 1 : 0) : 0)

const provider = ref<SaveProviderId>('local')
</script>

<template>
  <dialog ref="dialog" class="modal" @close="open = false">
    <div class="modal-box flex h-[80vh] max-w-5xl gap-0 overflow-hidden p-0">
      <aside class="flex w-56 shrink-0 flex-col border-r border-base-content/5 bg-base-200 p-3">
        <p class="px-3 pb-1 pt-2 text-xs font-semibold uppercase tracking-wider text-base-content/60">
          {{ game ? 'Options du jeu' : 'Options' }}
        </p>
        <p v-if="game" class="truncate px-3 pb-2 font-display font-semibold">{{ props.game?.title }}</p>
        <ul class="menu w-full">
          <li v-for="item in categories" :key="item.id">
            <button type="button" data-nav :class="{ 'menu-active': category === item.id }" @click="category = item.id">
              <component :is="item.icon" class="size-4" aria-hidden="true" /> {{ item.label }}
            </button>
          </li>
        </ul>
        <p v-if="game" class="mt-auto px-3 text-xs text-base-content/60">
          {{ overriddenCount }} réglage{{ overriddenCount > 1 ? 's' : '' }} personnalisé{{ overriddenCount > 1 ? 's' : '' }} pour ce jeu. Les autres suivent les options globales.
        </p>
      </aside>

      <section class="flex min-w-0 flex-1 flex-col">
        <header class="flex items-center gap-3 border-b border-base-content/5 px-6 py-4">
          <h2 class="font-display text-xl font-semibold">{{ categories.find(c => c.id === category)?.label }}</h2>
          <form method="dialog" class="ml-auto">
            <button class="btn btn-ghost btn-sm btn-square" aria-label="Fermer" data-nav><X class="size-4" /></button>
          </form>
        </header>

        <div class="flex-1 overflow-y-auto px-6 py-2">
          <template v-if="category === 'video'">
            <OptionRow label="Échelle de rendu" description="Multiplie la résolution interne du jeu." :scope="scope" :overridden="isOverridden('scale')" @reset="reset('scale')">
              <input
                type="range" min="1" max="4" step="1" class="range range-primary range-sm w-40" data-nav
                :value="video('scale')" @input="setVideo('scale', Number(($event.target as HTMLInputElement).value))"
              />
              <span class="w-8 text-right text-sm tabular-nums">{{ video('scale') }}×</span>
            </OptionRow>
            <OptionRow label="Anticrénelage (MSAA)" :scope="scope" :overridden="isOverridden('msaa')" @reset="reset('msaa')">
              <select
                class="select select-sm w-40" data-nav
                :value="video('msaa')" @change="setVideo('msaa', ($event.target as HTMLSelectElement).value as VideoOptions['msaa'])"
              >
                <option value="1">Désactivé</option>
                <option value="2">2×</option>
                <option value="4">4×</option>
              </select>
            </OptionRow>
            <OptionRow label="Limite d’images par seconde" :scope="scope" :overridden="isOverridden('fpsLimit')" @reset="reset('fpsLimit')">
              <div class="join" role="radiogroup" aria-label="Limite d’images par seconde">
                <button
                  v-for="v in (['30', '60', '120', '0'] as const)" :key="v"
                  type="button" role="radio" data-nav
                  class="join-item btn btn-sm"
                  :class="{ 'btn-primary': video('fpsLimit') === v }"
                  :aria-checked="video('fpsLimit') === v"
                  @click="setVideo('fpsLimit', v)"
                >{{ v === '0' ? 'Illimité' : v }}</button>
              </div>
            </OptionRow>
            <OptionRow label="Synchronisation verticale" description="Évite les déchirures d’image." :scope="scope" :overridden="isOverridden('vsync')" @reset="reset('vsync')">
              <input
                type="checkbox" class="toggle toggle-primary" data-nav
                :checked="video('vsync')" @change="setVideo('vsync', ($event.target as HTMLInputElement).checked)"
              />
            </OptionRow>
          </template>

          <template v-else-if="category === 'controls'">
            <OptionRow
              label="Disposition"
              :description="game ? 'Utiliser la disposition globale ou une disposition propre à ce jeu.' : 'Disposition utilisée par tous les jeux sans disposition propre.'"
              :scope="scope"
              :overridden="!!game?.controlsProfile"
              @reset="game && (game.controlsProfile = undefined)"
            >
              <select
                class="select select-sm w-48" data-nav
                :value="game?.controlsProfile ?? globalOptions.controlsProfile"
                @change="game ? (game.controlsProfile = ($event.target as HTMLSelectElement).value as 'default' | 'custom') : (globalOptions.controlsProfile = ($event.target as HTMLSelectElement).value as 'default' | 'custom')"
              >
                <option value="default">Any360 par défaut</option>
                <option value="custom">Personnalisée</option>
              </select>
            </OptionRow>
            <div class="py-4">
              <KeyBindingTable :bindings="bindings" />
            </div>
          </template>

          <template v-else-if="category === 'launch' && game">
            <OptionRow label="Version d’Any360" description="Le runtime utilisé pour lancer ce jeu.">
              <select v-model="game.any360Version" class="select select-sm w-48" data-nav>
                <option value="latest">Dernière (recommandée)</option>
                <option value="0.4.2">0.4.2</option>
                <option value="0.4.1">0.4.1</option>
              </select>
            </OptionRow>
            <OptionRow label="Arguments de lancement" description="Transmis tels quels au jeu Any360.">
              <input v-model="game.launchArguments" class="input input-sm w-64 font-mono" placeholder="--fps 60" data-nav />
            </OptionRow>
          </template>

          <template v-else-if="category === 'saves'">
            <div class="py-4">
              <SaveProviderList v-model="provider" :providers="providers" />
            </div>
          </template>

          <template v-else-if="category === 'interface'">
            <OptionRow label="Langue">
              <select v-model="globalOptions.language" class="select select-sm w-40" data-nav>
                <option value="fr">Français</option>
                <option value="en">English</option>
              </select>
            </OptionRow>
            <OptionRow label="Big Picture avec une manette" description="Ouvrir en Big Picture quand une manette est branchée.">
              <input v-model="globalOptions.bigPictureWithGamepad" type="checkbox" class="toggle toggle-primary" data-nav />
            </OptionRow>
            <OptionRow label="Lancer au démarrage du système">
              <input v-model="globalOptions.launchAtStartup" type="checkbox" class="toggle toggle-primary" data-nav />
            </OptionRow>
            <OptionRow label="Réduire les animations">
              <input v-model="globalOptions.reduceMotion" type="checkbox" class="toggle toggle-primary" data-nav />
            </OptionRow>
          </template>
        </div>
      </section>
    </div>
    <form method="dialog" class="modal-backdrop"><button aria-label="Fermer">Fermer</button></form>
  </dialog>
</template>
