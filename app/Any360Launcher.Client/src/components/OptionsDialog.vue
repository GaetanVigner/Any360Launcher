<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { Gamepad2, LayoutDashboard, Monitor, Rocket, X } from 'lucide-vue-next'
import { getExtensions } from '@GaetanVigner/client'
import { ButtonHints, OptionRow, type Game } from '@any360/ui'
import { getOptions, setOption } from '../launcher'

/**
 * Options, as a window over the current screen (Steam's Settings / game
 * Properties). From the title bar: the global options. From a game page: the
 * same options for that game, each row saying "Global" or "Personnalisé",
 * plus what only a game has (Lancement). Values are stored by the core
 * (/api/launcher/options); a game gets the ones its manifest maps.
 *
 * Modules add rows through 'launcher.options.<category>' extensions; a
 * category with no core rows (Contrôles, Interface) only appears when a
 * module fills it. Contrôles' rows get the game (absent: global).
 */
const props = defineProps<{ game?: Game }>()
// In Big Picture the window takes the whole screen, with Big Picture's bar of what each button does (left / right
// change a slider or a list, A switches, B goes back).
const route = useRoute()
const tv = computed(() => (route?.path ?? '').startsWith('/bigpicture'))
const open = defineModel<boolean>('open', { required: true })

const dialog = ref<HTMLDialogElement | null>(null)
watch(open, value => (value ? dialog.value?.showModal() : dialog.value?.close()), { flush: 'post' })

const interfaceRows = getExtensions('launcher.options.interface')
const controlsRows = getExtensions('launcher.options.controls')

type CategoryId = 'video' | 'controls' | 'launch' | 'interface'
const categories = computed(() => [
  { id: 'video' as const, label: 'Vidéo', icon: Monitor, show: true },
  { id: 'controls' as const, label: 'Contrôles', icon: Gamepad2, show: controlsRows.length > 0 },
  { id: 'launch' as const, label: 'Lancement', icon: Rocket, show: !!props.game },
  { id: 'interface' as const, label: 'Interface', icon: LayoutDashboard, show: !props.game && interfaceRows.length > 0 },
].filter(c => c.show))
const category = ref<CategoryId>('video')
const scope = computed(() => (props.game ? 'game' : 'global'))

const global = ref<Record<string, string>>({})
const overrides = ref<Record<string, string>>({})
const commandLine = ref<string[]>([])

async function load() {
  const options = await getOptions(props.game?.id)
  global.value = options.global
  overrides.value = options.overrides
  commandLine.value = options.arguments
}

watch([open, () => props.game], ([isOpen]) => {
  if (isOpen) {
    category.value = 'video'
    load()
  }
})

function value(key: string): string {
  return (props.game ? overrides.value[key] : undefined) ?? global.value[key] ?? ''
}

const overridden = (key: string) => !!props.game && key in overrides.value
const overriddenCount = computed(() => Object.keys(overrides.value).filter(k => k !== 'launchArguments').length)

async function set(key: string, next: string | null) {
  await setOption(props.game?.id, key, next)
  await load()
}
</script>

<template>
  <dialog ref="dialog" class="modal" @close="open = false">
    <div
      class="modal-box flex gap-0 overflow-hidden p-0"
      :class="tv ? 'h-screen max-h-none w-screen max-w-none flex-col rounded-none' : 'h-[80vh] max-w-5xl'"
    >
      <div class="flex min-h-0 flex-1">
      <aside class="flex w-56 shrink-0 flex-col border-r border-base-content/5 bg-base-200 p-3">
        <p class="px-3 pb-1 pt-2 text-xs font-semibold uppercase tracking-wider text-base-content/60">
          {{ game ? 'Options du jeu' : 'Options' }}
        </p>
        <p v-if="game" class="truncate px-3 pb-2 font-display font-semibold">{{ game.title }}</p>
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
            <OptionRow label="Échelle de rendu" description="Multiplie la résolution interne du jeu." :scope="scope" :overridden="overridden('scale')" @reset="set('scale', null)">
              <input
                type="range" min="1" max="4" step="1" class="range range-primary range-sm w-40" data-nav
                :value="value('scale') || '1'" @change="set('scale', ($event.target as HTMLInputElement).value)"
              />
              <span class="w-8 text-right text-sm tabular-nums">{{ value('scale') || '1' }}×</span>
            </OptionRow>
            <OptionRow label="Anticrénelage (MSAA)" :scope="scope" :overridden="overridden('msaa')" @reset="set('msaa', null)">
              <select class="select select-sm w-40" data-nav :value="value('msaa')" @change="set('msaa', ($event.target as HTMLSelectElement).value)">
                <option value="1">Désactivé</option>
                <option value="2">2×</option>
                <option value="4">4×</option>
              </select>
            </OptionRow>
            <OptionRow label="Limite d’images par seconde" :scope="scope" :overridden="overridden('fpsLimit')" @reset="set('fpsLimit', null)">
              <div class="join" role="radiogroup" aria-label="Limite d’images par seconde">
                <button
                  v-for="v in ['30', '60', '120', '0']" :key="v"
                  type="button" role="radio" data-nav class="join-item btn btn-sm"
                  :class="{ 'btn-primary': value('fpsLimit') === v }" :aria-checked="value('fpsLimit') === v"
                  @click="set('fpsLimit', v)"
                >{{ v === '0' ? 'Illimité' : v }}</button>
              </div>
            </OptionRow>
            <OptionRow label="Synchronisation verticale" description="Évite les déchirures d’image." :scope="scope" :overridden="overridden('vsync')" @reset="set('vsync', null)">
              <input
                type="checkbox" class="toggle toggle-primary" data-nav
                :checked="value('vsync') === 'true'" @change="set('vsync', String(($event.target as HTMLInputElement).checked))"
              />
            </OptionRow>
            <OptionRow label="Compteur d’images par seconde" description="Affiché par Any360 en haut à gauche de l’image : images par seconde, temps d’image, médiane et creux (10 % / 1 %), temps GPU." :scope="scope" :overridden="overridden('fpsOverlay')" @reset="set('fpsOverlay', null)">
              <input
                type="checkbox" class="toggle toggle-primary" data-nav aria-label="Compteur d’images par seconde"
                :checked="value('fpsOverlay') === 'true'" @change="set('fpsOverlay', String(($event.target as HTMLInputElement).checked))"
              />
            </OptionRow>
          </template>

          <template v-else-if="category === 'controls'">
            <component :is="row" v-for="(row, index) in controlsRows" :key="index" :game="game" />
          </template>

          <template v-else-if="category === 'launch' && game">
            <OptionRow label="Arguments supplémentaires" description="Ajoutés à la fin de la ligne de commande du jeu.">
              <input
                class="input input-sm w-72 font-mono" placeholder="--option=valeur" data-nav
                :value="overrides.launchArguments ?? ''"
                @change="set('launchArguments', ($event.target as HTMLInputElement).value || null)"
              />
            </OptionRow>
            <div class="flex flex-col gap-2 py-4">
              <p class="font-medium">Ligne de commande</p>
              <p class="text-xs text-base-content/60">
                Ce que le launcher passe au jeu : les arguments de son manifeste, les options qu’il déclare comprendre, puis les vôtres.
              </p>
              <pre class="overflow-x-auto rounded-box bg-base-300 p-4 text-xs"><code>{{ commandLine.join('\n') || '—' }}</code></pre>
            </div>
          </template>

          <template v-else-if="category === 'interface'">
            <component :is="row" v-for="(row, index) in interfaceRows" :key="index" />
          </template>
        </div>
      </section>
      </div>
      <ButtonHints
        v-if="tv" data-hints
        :hints="[{ button: '◀ ▶', label: 'Changer' }, { button: 'A', label: 'Choisir' }, { button: 'B', label: 'Retour' }]"
      />
    </div>
    <form method="dialog" class="modal-backdrop"><button aria-label="Fermer">Fermer</button></form>
  </dialog>
</template>
