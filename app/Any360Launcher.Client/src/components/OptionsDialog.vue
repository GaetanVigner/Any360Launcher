<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { Gamepad2, Languages, LayoutDashboard, Monitor, Rocket, X } from 'lucide-vue-next'
import { getExtensions } from '@GaetanVigner/client'
import { ButtonHints, LOCALES, OptionRow, type Game } from '@any360/ui'
import { t } from '../i18n'
import { applyLanguage, getEnvironment, getOptions, setOption } from '../launcher'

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

type CategoryId = 'video' | 'game' | 'controls' | 'launch' | 'interface'
const categories = computed(() => [
  { id: 'video' as const, label: t('launcher.options.video'), icon: Monitor, show: true },
  { id: 'game' as const, label: t('launcher.options.game'), icon: Languages, show: true },
  { id: 'controls' as const, label: t('launcher.options.controls'), icon: Gamepad2, show: controlsRows.length > 0 },
  { id: 'launch' as const, label: t('launcher.options.launch'), icon: Rocket, show: !!props.game },
  { id: 'interface' as const, label: t('launcher.options.interface'), icon: LayoutDashboard, show: !props.game },
].filter(c => c.show))
const category = ref<CategoryId>('video')
const scope = computed(() => (props.game ? 'game' : 'global'))

const global = ref<Record<string, string>>({})
const overrides = ref<Record<string, string>>({})
const commandLine = ref<string[]>([])
/** The features the game's build supports (from the catalog); null: every one, as for the global options. */
const features = ref<string[] | null>(null)

async function load() {
  const options = await getOptions(props.game?.id)
  global.value = options.global
  overrides.value = options.overrides
  commandLine.value = options.arguments
  features.value = props.game ? options.features ?? null : null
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

/** The console's languages a game can be given (Any360's --any360_language ids), by their own names; English is the default. */
const GAME_LANGUAGES = [
  ['1', 'English'], ['4', 'Français'], ['5', 'Español'], ['3', 'Deutsch'], ['6', 'Italiano'], ['9', 'Português'],
  ['11', 'Polski'], ['12', 'Русский'], ['2', '日本語'], ['7', '한국어'], ['10', '简体中文'], ['8', '繁體中文'],
] as const

/** False when this game's build does not support the feature: its row is shown greyed out, saying so. */
const supported = (feature: string) => !features.value || features.value.some(f => f.toLowerCase() === feature.toLowerCase())
const help = (feature: string, text: string) => (supported(feature) ? text : t('launcher.options.notSupported'))

const overridden = (key: string) => !!props.game && key in overrides.value
const overriddenCount = computed(() => Object.keys(overrides.value).filter(k => k !== 'launchArguments').length)

/** The system's language, by its own name ("Système (Français)"), from what the core says. */
const systemLanguage = ref('')
const systemLanguageName = computed(() => LOCALES.find(l => l.code === systemLanguage.value)?.name ?? systemLanguage.value)
watch(open, async isOpen => {
  if (isOpen) systemLanguage.value = (await getEnvironment())?.systemLocale ?? ''
}, { immediate: true })

/** The launcher's language ("" follows the system): saved, then the page switches to it. */
async function setLanguage(next: string) {
  await set('language', next || null)
  await applyLanguage()
}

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
      <aside class="flex w-56 shrink-0 flex-col border-r border-base-content/5 bg-base-200 p-3" data-nav-group="menu">
        <p class="px-3 pb-1 pt-2 text-xs font-semibold uppercase tracking-wider text-base-content/60">
          {{ game ? t('launcher.options.gameTitle') : t('launcher.options.title') }}
        </p>
        <p v-if="game" class="truncate px-3 pb-2 font-display font-semibold">{{ game.title }}</p>
        <ul class="menu w-full">
          <li v-for="item in categories" :key="item.id">
            <button type="button" data-nav :class="{ 'menu-active': category === item.id }" :aria-current="category === item.id ? 'true' : undefined" @click="category = item.id">
              <component :is="item.icon" class="size-4" aria-hidden="true" /> {{ item.label }}
            </button>
          </li>
        </ul>
        <p v-if="game" class="mt-auto px-3 text-xs text-base-content/60">
          {{ t('launcher.options.overridden', { count: overriddenCount }) }}
        </p>
      </aside>

      <section class="flex min-w-0 flex-1 flex-col" data-nav-group="content" data-nav-back="menu">
        <header class="flex items-center gap-3 border-b border-base-content/5 px-6 py-4">
          <h2 class="font-display text-xl font-semibold">{{ categories.find(c => c.id === category)?.label }}</h2>
          <form method="dialog" class="ml-auto">
            <button class="btn btn-ghost btn-sm btn-square" :aria-label="t('launcher.close')" data-nav><X class="size-4" /></button>
          </form>
        </header>

        <div class="flex-1 overflow-y-auto px-6 py-2">
          <template v-if="category === 'video'">
            <OptionRow :label="t('launcher.options.scale')" :description="t('launcher.options.scaleHelp')" :scope="scope" :overridden="overridden('scale')" @reset="set('scale', null)">
              <input
                type="range" min="1" max="4" step="1" class="range range-primary range-sm w-40" data-nav
                :value="value('scale') || '1'" @change="set('scale', ($event.target as HTMLInputElement).value)"
              />
              <span class="w-8 text-right text-sm tabular-nums">{{ value('scale') || '1' }}×</span>
            </OptionRow>
            <OptionRow :label="t('launcher.options.msaa')" :scope="scope" :overridden="overridden('msaa')" @reset="set('msaa', null)">
              <select class="select select-sm w-40" data-nav :value="value('msaa')" @change="set('msaa', ($event.target as HTMLSelectElement).value)">
                <option value="1">{{ t('launcher.options.off') }}</option>
                <option value="2">2×</option>
                <option value="4">4×</option>
              </select>
            </OptionRow>
            <OptionRow :label="t('launcher.options.fpsLimit')" :scope="scope" :overridden="overridden('fpsLimit')" @reset="set('fpsLimit', null)">
              <div class="join" role="radiogroup" :aria-label="t('launcher.options.fpsLimit')">
                <button
                  v-for="v in ['30', '60', '120', '0']" :key="v"
                  type="button" role="radio" data-nav class="join-item btn btn-sm"
                  :class="{ 'btn-primary': value('fpsLimit') === v }" :aria-checked="value('fpsLimit') === v"
                  @click="set('fpsLimit', v)"
                >{{ v === '0' ? t('launcher.options.unlimited') : v }}</button>
              </div>
            </OptionRow>
            <OptionRow :label="t('launcher.options.vsync')" :description="t('launcher.options.vsyncHelp')" :scope="scope" :overridden="overridden('vsync')" @reset="set('vsync', null)">
              <input
                type="checkbox" class="toggle toggle-primary" data-nav
                :checked="value('vsync') === 'true'" @change="set('vsync', String(($event.target as HTMLInputElement).checked))"
              />
            </OptionRow>
            <OptionRow :label="t('launcher.options.fpsOverlay')" :description="help('fpsOverlay', t('launcher.options.fpsOverlayHelp'))" :scope="scope" :overridden="overridden('fpsOverlay')" @reset="set('fpsOverlay', null)">
              <input
                type="checkbox" class="toggle toggle-primary" data-nav data-option="fpsOverlay" :aria-label="t('launcher.options.fpsOverlay')"
                :disabled="!supported('fpsOverlay')"
                :checked="value('fpsOverlay') === 'true'" @change="set('fpsOverlay', String(($event.target as HTMLInputElement).checked))"
              />
            </OptionRow>
            <OptionRow :label="t('launcher.options.fsr')" :description="help('fsr', t('launcher.options.fsrHelp'))" :scope="scope" :overridden="overridden('fsr')" @reset="set('fsr', null)">
              <input
                type="checkbox" class="toggle toggle-primary" data-nav data-option="fsr" :aria-label="t('launcher.options.fsr')"
                :disabled="!supported('fsr')"
                :checked="value('fsr') === 'true'" @change="set('fsr', String(($event.target as HTMLInputElement).checked))"
              />
            </OptionRow>
            <OptionRow
              v-if="value('fsr') === 'true' && supported('fsr')"
              :label="t('launcher.options.fsrSharpness')" :description="t('launcher.options.fsrSharpnessHelp')"
              :scope="scope" :overridden="overridden('fsrSharpness')" @reset="set('fsrSharpness', null)"
            >
              <input
                type="range" min="0" max="2" step="0.1" class="range range-primary range-sm w-40" data-nav data-option="fsrSharpness"
                :aria-label="t('launcher.options.fsrSharpness')"
                :value="value('fsrSharpness') || '0.2'" @change="set('fsrSharpness', ($event.target as HTMLInputElement).value)"
              />
              <span class="w-8 text-right text-sm tabular-nums">{{ Number(value('fsrSharpness') || '0.2').toFixed(1) }}</span>
            </OptionRow>
          </template>

          <template v-else-if="category === 'game'">
            <OptionRow :label="t('launcher.options.gameLanguage')" :description="help('gameLanguage', t('launcher.options.gameLanguageHelp'))" :scope="scope" :overridden="overridden('gameLanguage')" @reset="set('gameLanguage', null)">
              <select
                class="select select-sm w-48" data-nav data-option="gameLanguage" :aria-label="t('launcher.options.gameLanguage')"
                :disabled="!supported('gameLanguage')"
                :value="value('gameLanguage') || '1'" @change="set('gameLanguage', ($event.target as HTMLSelectElement).value)"
              >
                <option v-for="[id, name] in GAME_LANGUAGES" :key="id" :value="id">{{ name }}</option>
              </select>
            </OptionRow>
          </template>

          <template v-else-if="category === 'controls'">
            <component :is="row" v-for="(row, index) in controlsRows" :key="index" :game="game" />
          </template>

          <template v-else-if="category === 'launch' && game">
            <OptionRow :label="t('launcher.options.extraArguments')" :description="t('launcher.options.extraArgumentsHelp')">
              <input
                class="input input-sm w-72 font-mono" :placeholder="t('launcher.options.argumentPlaceholder')" data-nav
                :value="overrides.launchArguments ?? ''"
                @change="set('launchArguments', ($event.target as HTMLInputElement).value || null)"
              />
            </OptionRow>
            <div class="flex flex-col gap-2 py-4">
              <p class="font-medium">{{ t('launcher.options.commandLine') }}</p>
              <p class="text-xs text-base-content/60">
                {{ t('launcher.options.commandLineHelp') }}
              </p>
              <pre class="overflow-x-auto rounded-box bg-base-300 p-4 text-xs"><code>{{ commandLine.join('\n') || '—' }}</code></pre>
            </div>
          </template>

          <template v-else-if="category === 'interface'">
            <OptionRow :label="t('launcher.options.language')" :description="t('launcher.options.languageHelp')">
              <select class="select select-sm w-48" data-nav data-language :value="value('language')" @change="setLanguage(($event.target as HTMLSelectElement).value)">
                <option value="">{{ t('launcher.options.languageSystem', { language: systemLanguageName }) }}</option>
                <option v-for="l in LOCALES" :key="l.code" :value="l.code">{{ l.name }}</option>
              </select>
            </OptionRow>
            <component :is="row" v-for="(row, index) in interfaceRows" :key="index" />
          </template>
        </div>
      </section>
      </div>
      <ButtonHints
        v-if="tv" data-hints
        :hints="[{ button: '◀ ▶', label: t('launcher.hints.change') }, { button: 'A', label: t('launcher.hints.choose') }, { button: 'B', label: t('launcher.hints.back') }]"
      />
    </div>
    <form method="dialog" class="modal-backdrop"><button :aria-label="t('launcher.close')">{{ t('launcher.close') }}</button></form>
  </dialog>
</template>
