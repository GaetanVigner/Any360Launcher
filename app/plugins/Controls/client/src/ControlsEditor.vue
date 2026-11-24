<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { RotateCcw, TriangleAlert } from 'lucide-vue-next'
import { getOptions, notify, setOption } from '@any360/launcher'
import ControllerDiagram from './ControllerDiagram.vue'
import { ANCHORS, VIEWBOX } from './anchors'
import { glyphUrl, POSITION_NAMES } from './glyphs'
import {
  duplicates, identity, layoutOf, PLAYERS, POSITIONS, readLayouts, TARGETS, valid, writeLayouts,
  type Layout, type Layouts, type Position, type Target,
} from './layout'
import { FAMILY_NAMES, usePads, type Direction, type Family } from './pads'
import { playerColor, PLAYER_COLOR_NAMES, rumble } from './players'

/**
 * The remap page: the Xbox 360 controller the title reads, its controls in two columns with a line from the selected
 * one to its place on the drawing (Steam's controller configuration does the same), each showing the button of the
 * player's pad that does it. Choose a control (A on an Xbox pad, X on a PlayStation one, A on a Switch one, a click,
 * Enter), then press the button that should do it: on the pad that chose it, or any pad (or a button of the list)
 * when chosen with the mouse or keyboard. Controls sharing a button are shown in red and the layout cannot be saved
 * until each control has its own. Every pad moves through the page with its D-pad or left stick.
 *
 * One tab for the layout all players share, one per split-screen player (their own layout, or the shared one). The
 * page follows the pad last touched to its player's tab. Saved as the "inputBindings" option, globally or for one game
 * (then "Personnalisé", with a way back to the global layout).
 */
const props = defineProps<{ game?: { id: string; title?: string }; fullscreen?: boolean }>()
const emit = defineEmits<{ close: [] }>()

const root = ref<HTMLElement | null>(null)
const area = ref<HTMLElement | null>(null)

const value = ref<string | null>(null)
const globalValue = ref<string | null>(null)
const overridden = ref(false)
const saved = ref<Layouts>(readLayouts(null))
const draft = ref<Layouts>(readLayouts(null))
const tab = ref<number | null>(null)
const selected = ref<Target>('a')
const lastFamily = ref<Family>('xbox360')

async function load() {
  try {
    const options = await getOptions(props.game?.id)
    globalValue.value = options.global.inputBindings ?? null
    overridden.value = !!props.game && 'inputBindings' in options.overrides
    value.value = (props.game ? options.overrides.inputBindings : undefined) ?? globalValue.value
  } catch {
    value.value = null
  }

  saved.value = readLayouts(value.value)
  draft.value = readLayouts(value.value)
}
watch(() => props.game?.id, load, { immediate: true })

const layout = computed<Layout>(() => layoutOf(draft.value, tab.value))
const ownLayout = computed(() => tab.value !== null && draft.value.players[tab.value] !== null)
const errors = computed(() => duplicates(layout.value))
const allValid = computed(() => valid(draft.value))
const changed = computed(() => JSON.stringify(draft.value) !== JSON.stringify(saved.value))
const otherTabErrors = computed(() =>
  // A player with the shared layout shares its problems: only the shared tab and players' own layouts are flagged.
  [null, ...Array.from({ length: PLAYERS }, (_, i) => i)]
    .filter(t => t !== tab.value && (t === null || draft.value.players[t]) && duplicates(layoutOf(draft.value, t)).size > 0))

// --- Pads ------------------------------------------------------------------------------------------------------------

/** Choosing a control's button: which control, from which pad (null: any), until when. */
const capture = ref<{ target: Target; pad: number | null; until: number } | null>(null)
let captureTimer: number | undefined
const CAPTURE_MS = 6000

const padOf = (player: number | null) => (player === null ? undefined : pads.value.find(p => p.player === player))
const family = computed<Family>(() => padOf(tab.value)?.family ?? lastFamily.value)
const hintFamily = computed<Family>(() => lastFamily.value)

let choosingPad: number | null = null

let followed = false
const { pads } = usePads({
  touched(pad) {
    lastFamily.value = pad.family
    // Several pads: the page opens on the player of the first pad used, then only LB / RB or a click change player.
    if (!followed && !capture.value && pads.value.length > 1) {
      followed = true
      selectTab(pad.player)
    }
  },
  move(direction) {
    move(direction)
  },
  press(position, pad, meaning) {
    if (capture.value) {
      if (capture.value.pad === null || capture.value.pad === pad.index) {
        assign(position)
      }
      return
    }

    if (!inPage()) {
      return
    }

    if (meaning === 'confirm') {
      choosingPad = pad.index
      ;(document.activeElement as HTMLElement | null)?.click()
      choosingPad = null
    } else if (meaning === 'back') {
      leave()
    } else if (position === 'start') {
      void save()
    } else if (position === 'left_shoulder' || position === 'right_shoulder') {
      cycleTab(position === 'left_shoulder' ? -1 : 1)
    } else if (position === 'north') {
      resetTab()
    } else if (position === 'west') {
      undo()
    }
  },
}, () => !capture.value)

/** Shows a tab; a player's tab makes that player's pad rumble, so the player in hand knows whose layout this is. */
function selectTab(next: number | null) {
  tab.value = next
  const pad = padOf(next)
  if (pad) rumble(pad.index)
}

function cycleTab(delta: number) {
  const order = [null, ...Array.from({ length: PLAYERS }, (_, i) => i)]
  selectTab(order[(order.indexOf(tab.value) + delta + order.length) % order.length] ?? null)
}

const accent = computed(() => playerColor(tab.value))

// --- Focus and the line -------------------------------------------------------------------------------------------

function inPage(): boolean {
  const active = document.activeElement
  return !!root.value && (!active || active === document.body || root.value.contains(active))
}

function stops(): HTMLElement[] {
  return [...(root.value?.querySelectorAll<HTMLElement>('[data-nav]:not([disabled])') ?? [])]
}

/** The stop nearest in `direction` (straight ahead first), as the launcher's spatial navigation does. */
function move(direction: Direction) {
  const all = stops()
  const current = document.activeElement as HTMLElement | null
  if (!current || !all.includes(current)) {
    root.value?.querySelector<HTMLElement>(`[data-target="${selected.value}"]`)?.focus()
    return
  }

  const from = current.getBoundingClientRect()
  const fx = from.left + from.width / 2
  const fy = from.top + from.height / 2
  let best: HTMLElement | undefined
  let bestScore = Number.POSITIVE_INFINITY
  for (const el of all) {
    if (el === current) continue
    const r = el.getBoundingClientRect()
    const dx = r.left + r.width / 2 - fx
    const dy = r.top + r.height / 2 - fy
    const along = direction === 'left' ? -dx : direction === 'right' ? dx : direction === 'up' ? -dy : dy
    const across = direction === 'left' || direction === 'right' ? Math.abs(dy) : Math.abs(dx)
    if (along <= 1) continue
    const score = along + across * 2.5
    if (score < bestScore) {
      bestScore = score
      best = el
    }
  }

  best?.focus()
  best?.scrollIntoView({ block: 'nearest' })
}

function onFocusIn(event: FocusEvent) {
  const target = (event.target as HTMLElement).closest<HTMLElement>('[data-target]')?.dataset.target as Target | undefined
  if (target && !capture.value) {
    selected.value = target
  }
}

const line = ref<string | null>(null)

/** From the selected entry's inner edge to its control on the drawing, with an elbow (Steam's lines). */
function drawLine() {
  const box = area.value?.getBoundingClientRect()
  const entry = root.value?.querySelector<HTMLElement>(`[data-target="${selected.value}"]`)?.getBoundingClientRect()
  const svg = area.value?.querySelector('[data-diagram]')?.getBoundingClientRect()
  if (!box || !entry || !svg || svg.width === 0) {
    line.value = null
    return
  }

  // preserveAspectRatio "xMidYMid meet": one scale, centred.
  const scale = Math.min(svg.width / VIEWBOX.width, svg.height / VIEWBOX.height)
  const ox = svg.left + (svg.width - VIEWBOX.width * scale) / 2 - box.left
  const oy = svg.top + (svg.height - VIEWBOX.height * scale) / 2 - box.top
  const anchor = ANCHORS[selected.value]
  const ax = ox + anchor.x * scale
  const ay = oy + anchor.y * scale
  const left = TARGETS.find(t => t.id === selected.value)?.side === 'left'
  const sx = (left ? entry.right : entry.left) - box.left
  const sy = entry.top + entry.height / 2 - box.top
  const ex = ax + (left ? -1 : 1) * anchor.r * scale
  const elbow = sx + (ex - sx) * 0.35
  line.value = `M${sx},${sy} L${elbow},${sy} L${ex},${ay}`
}

let resize: ResizeObserver | undefined
onMounted(() => {
  resize = new ResizeObserver(() => drawLine())
  if (area.value) resize.observe(area.value)
  window.addEventListener('keydown', onKey, true)
  void nextTick(drawLine)
})
onBeforeUnmount(() => {
  resize?.disconnect()
  window.removeEventListener('keydown', onKey, true)
  window.clearTimeout(captureTimer)
})
watch([selected, tab, () => props.fullscreen], () => nextTick(drawLine))

// --- Choosing a button --------------------------------------------------------------------------------------------

function choose(target: Target) {
  selected.value = target
  capture.value = { target, pad: choosingPad, until: Date.now() + CAPTURE_MS }
  window.clearTimeout(captureTimer)
  captureTimer = window.setTimeout(() => (capture.value = null), CAPTURE_MS)
}

function assign(position: Position) {
  const target = capture.value?.target
  capture.value = null
  window.clearTimeout(captureTimer)
  if (!target) return
  if (tab.value === null) {
    draft.value.shared = { ...draft.value.shared, [target]: position }
  } else {
    draft.value.players[tab.value] = { ...layoutOf(draft.value, tab.value), [target]: position }
  }

  void nextTick(() => root.value?.querySelector<HTMLElement>(`[data-target="${target}"]`)?.focus())
}

function cancelCapture() {
  const target = capture.value?.target
  capture.value = null
  window.clearTimeout(captureTimer)
  if (target) void nextTick(() => root.value?.querySelector<HTMLElement>(`[data-target="${target}"]`)?.focus())
}

/** Échap cancels a choice (and only that: the window around stays open); the arrows move inside the page. */
function onKey(event: KeyboardEvent) {
  if (capture.value) {
    if (event.key === 'Escape') {
      event.preventDefault()
      event.stopImmediatePropagation()
      cancelCapture()
    }
    return
  }

  if (event.key === 'Escape' && props.fullscreen) {
    event.preventDefault()
    leave()
    return
  }

  const direction = ({ ArrowUp: 'up', ArrowDown: 'down', ArrowLeft: 'left', ArrowRight: 'right' } as const)[event.key as 'ArrowUp']
  if (direction && root.value?.contains(document.activeElement) && (document.activeElement as HTMLElement).tagName !== 'INPUT') {
    event.preventDefault()
    event.stopImmediatePropagation()
    move(direction)
  }
}

// --- Tabs and actions ---------------------------------------------------------------------------------------------

function resetTab() {
  if (tab.value === null) {
    draft.value.shared = identity()
  } else {
    draft.value.players[tab.value] = null
  }
}

function undo() {
  draft.value = readLayouts(value.value)
  capture.value = null
}

async function save() {
  if (!allValid.value || !changed.value) return
  let next = writeLayouts(draft.value, value.value)
  // A game going back to "every control on its own button" while the global layout moves some: say so explicitly.
  if (props.game && next === null && globalValue.value) {
    next = JSON.stringify({ version: 1, profiles: {} })
  }

  try {
    await setOption(props.game?.id, 'inputBindings', next)
    await load()
    notify('Disposition enregistrée.', 'success')
  } catch {
    notify('La disposition n’a pas pu être enregistrée.', 'error')
  }
}

async function useGlobal() {
  await setOption(props.game?.id, 'inputBindings', null)
  await load()
}

function leave() {
  if (props.fullscreen) {
    emit('close')
  } else {
    root.value?.closest('dialog')?.close()
  }
}

const tabs = computed(() => [
  { id: null as number | null, label: 'Tous les joueurs', short: 'Tous' },
  ...Array.from({ length: PLAYERS }, (_, i) => ({ id: i as number | null, label: `Joueur ${i + 1}`, short: `${i + 1}` })),
])

/** What the tab edits, in words. */
const scopeText = computed(() => {
  if (tab.value === null) return 'La disposition de tous les joueurs qui n’ont pas la leur.'
  const who = `Joueur ${tab.value + 1} (${PLAYER_COLOR_NAMES[tab.value]})`
  return ownLayout.value ? `${who} : sa propre disposition.` : `${who} : la disposition de tous les joueurs ; changer un contrôle lui donne la sienne.`
})

const hints = computed(() => {
  const confirm = hintFamily.value === 'switch' ? 'east' : 'south'
  const back = hintFamily.value === 'switch' ? 'south' : 'east'
  return [
    { position: 'left_shoulder' as Position, also: 'right_shoulder' as Position, label: 'Joueur', action: () => cycleTab(1), disabled: false },
    { position: confirm as Position, label: 'Choisir', action: () => (document.activeElement as HTMLElement | null)?.click(), disabled: false },
    { position: 'north' as Position, label: tab.value === null ? 'Par défaut' : 'Disposition commune', action: resetTab, disabled: tab.value !== null && !ownLayout.value },
    { position: 'west' as Position, label: 'Annuler', action: undo, disabled: !changed.value },
    { position: back as Position, label: 'Retour', action: leave, disabled: false },
    { position: 'start' as Position, label: 'Valider', action: () => void save(), disabled: !changed.value || !allValid.value },
  ]
})

const left = TARGETS.filter(t => t.side === 'left')
const right = TARGETS.filter(t => t.side === 'right')
const xbox = (own: Position) => glyphUrl('xbox360', own)
</script>

<template>
  <div
    ref="root" class="flex min-h-0 flex-col" :class="fullscreen ? 'h-full gap-4' : 'gap-3'"
    data-controls @focusin="onFocusIn"
  >
    <!-- Whose layout: a strip of players, each with its number and colour (cards in Big Picture, tabs on the desktop). -->
    <div v-if="fullscreen" role="tablist" class="grid grid-cols-5 gap-3 px-10" data-players>
      <button
        v-for="t in tabs" :key="String(t.id)" type="button" role="tab" data-nav :aria-selected="tab === t.id"
        class="relative flex items-center gap-2.5 overflow-hidden rounded-box border-2 bg-base-200 py-2 pl-4 pr-3 text-left transition"
        :style="tab === t.id ? { borderColor: playerColor(t.id), background: `color-mix(in oklab, ${playerColor(t.id)} 22%, transparent)` } : { borderColor: 'transparent' }"
        @click="selectTab(t.id)"
      >
        <span class="absolute inset-y-0 left-0 w-1.5" :style="{ background: playerColor(t.id) }" />
        <span
          class="grid size-9 shrink-0 place-items-center rounded-full text-lg font-bold text-white"
          :style="{ background: playerColor(t.id) }"
        >{{ t.id === null ? '★' : t.id + 1 }}</span>
        <span class="min-w-0">
          <span class="block truncate font-semibold">{{ t.id === null ? 'Tous' : t.label }}</span>
          <span class="block truncate text-sm text-base-content/60">
            <template v-if="t.id === null">Commune</template>
            <template v-else>{{ padOf(t.id) ? FAMILY_NAMES[padOf(t.id)!.family] : 'Sans manette' }}</template>
          </span>
        </span>
        <span v-if="t.id !== null && draft.players[t.id]" class="ml-auto size-2 shrink-0 rounded-full bg-base-content/70" title="Disposition propre" />
        <TriangleAlert v-if="otherTabErrors.includes(t.id)" class="ml-auto size-5 shrink-0 text-error" aria-label="Boutons en double" />
      </button>
    </div>

    <div v-else class="flex flex-wrap items-center gap-2">
      <div role="tablist" class="tabs tabs-box tabs-sm" data-players>
        <button
          v-for="t in tabs" :key="String(t.id)" type="button" role="tab" data-nav class="tab gap-1.5"
          :class="{ 'tab-active': tab === t.id }" :aria-selected="tab === t.id"
          :style="tab === t.id ? { boxShadow: `inset 0 -3px 0 ${playerColor(t.id)}` } : {}"
          @click="selectTab(t.id)"
        >
          <span class="grid size-5 place-items-center rounded-full text-[0.7rem] font-bold text-white" :style="{ background: playerColor(t.id) }">
            {{ t.id === null ? '★' : t.id + 1 }}
          </span>
          {{ t.label }}
          <span v-if="t.id !== null && padOf(t.id)" class="text-xs text-base-content/60">{{ FAMILY_NAMES[padOf(t.id)!.family] }}</span>
          <TriangleAlert v-if="otherTabErrors.includes(t.id)" class="size-3.5 text-error" aria-label="Boutons en double" />
        </button>
      </div>
      <span v-if="game" class="badge" :class="overridden ? 'badge-primary' : 'badge-ghost'">{{ overridden ? 'Personnalisé' : 'Global' }}</span>
      <button v-if="game && overridden" type="button" data-nav class="btn btn-ghost btn-xs" @click="useGlobal">Revenir au global</button>
    </div>

    <div class="flex min-h-0 flex-col" :class="fullscreen ? 'flex-1 gap-4 overflow-y-auto pb-4' : 'gap-3'">
    <p class="flex flex-wrap items-center gap-2 border-l-4 pl-3" :class="fullscreen ? 'mx-10 text-base' : 'text-sm'" :style="{ borderColor: accent }" data-scope>
      <span>{{ scopeText }}</span>
      <span v-if="!pads.length" class="text-base-content/60">Aucune manette détectée : choisissez un contrôle puis le bouton dans la liste.</span>
      <template v-if="fullscreen && game">
        <span class="badge ml-auto" :class="overridden ? 'badge-primary' : 'badge-ghost'">{{ overridden ? 'Personnalisé' : 'Global' }}</span>
        <button v-if="overridden" type="button" data-nav class="btn btn-ghost btn-sm" @click="useGlobal">Revenir au global</button>
      </template>
    </p>

    <div
      ref="area" class="relative grid items-center gap-4"
      :class="fullscreen ? 'grid-cols-[minmax(13rem,1fr)_minmax(0,2.6fr)_minmax(13rem,1fr)] px-10' : 'shrink-0 grid-cols-[minmax(11rem,1fr)_minmax(0,2.4fr)_minmax(11rem,1fr)]'"
    >
      <ul v-for="(column, side) in [left, right]" :key="side" class="flex flex-col gap-1.5" :class="side === 0 ? 'order-1' : 'order-3'">
        <li v-for="t in column" :key="t.id">
          <button
            type="button" data-nav :data-target="t.id"
            class="flex w-full items-center gap-2 rounded-box border-2 px-2.5 py-1 text-left text-sm transition-colors focus-visible:outline-none"
            :class="[errors.has(t.id) ? 'border-error bg-error/10 text-error' : selected === t.id ? '' : 'border-base-content/10 bg-base-200', side === 1 ? 'flex-row-reverse text-right' : '']"
            :style="!errors.has(t.id) && selected === t.id ? { borderColor: accent, background: `color-mix(in oklab, ${accent} 18%, transparent)` } : {}"
            :aria-label="`${t.label} : ${POSITION_NAMES[layout[t.id]]}${errors.has(t.id) ? ' (bouton en double)' : ''}`"
            @click="choose(t.id)"
          >
            <img v-if="xbox(t.own)" :src="xbox(t.own)!" alt="" class="size-6 shrink-0" />
            <span class="min-w-0 flex-1 truncate font-medium">{{ t.label }}</span>
            <span v-if="capture?.target === t.id" class="loading loading-dots loading-xs" aria-label="En attente d’un bouton" />
            <img v-else-if="glyphUrl(family, layout[t.id])" :src="glyphUrl(family, layout[t.id])!" :alt="POSITION_NAMES[layout[t.id]]" class="size-7 shrink-0" data-bound />
          </button>
        </li>
      </ul>

      <div class="order-2 flex h-full min-h-56 items-center">
        <ControllerDiagram :selected="selected" :errors="errors" :accent="accent" :player="tab" />
      </div>

      <svg class="pointer-events-none absolute inset-0 h-full w-full overflow-visible" aria-hidden="true">
        <path v-if="line" :d="line" fill="none" stroke-width="2.5" :stroke="errors.has(selected) ? 'var(--color-error)' : accent" />
      </svg>
    </div>

    <div v-if="capture" class="flex flex-col gap-2 rounded-box border-2 bg-base-200 p-3" :class="fullscreen ? 'mx-10' : ''" :style="{ borderColor: accent }" role="status">
      <p class="text-sm">
        <span class="font-semibold">{{ TARGETS.find(t => t.id === capture!.target)?.label }}</span>
        <template v-if="tab !== null"> (joueur {{ tab + 1 }})</template> :
        appuyez sur le bouton {{ capture.pad === null ? 'd’une manette' : 'de la manette' }}, ou choisissez-le ici.
        <kbd class="kbd kbd-sm">Échap</kbd> annule.
      </p>
      <div class="flex flex-wrap gap-1">
        <button
          v-for="p in POSITIONS" :key="p" type="button" class="btn btn-ghost btn-square btn-sm" :title="POSITION_NAMES[p]"
          :aria-label="POSITION_NAMES[p]" data-position @click="assign(p)"
        >
          <img v-if="glyphUrl(family, p)" :src="glyphUrl(family, p)!" alt="" class="size-6" />
        </button>
        <button type="button" class="btn btn-ghost btn-sm ml-auto" @click="cancelCapture">Annuler</button>
      </div>
    </div>

    <div v-if="!allValid" role="alert" class="alert alert-error alert-soft py-2 text-sm" :class="fullscreen ? 'mx-10' : ''">
      <TriangleAlert class="size-4" />
      Des contrôles partagent un bouton (en rouge) : donnez à chacun le sien pour pouvoir valider.
    </div>

    </div>

    <!-- Big Picture: what each button does, in its bottom bar (each hint is also a button for the mouse). -->
    <footer v-if="fullscreen" class="flex shrink-0 flex-wrap justify-end gap-2 border-t border-base-content/5 bg-base-300 px-8 py-3" data-hints>
      <button
        v-for="h in hints" :key="h.label" type="button" class="btn btn-ghost gap-2" :disabled="h.disabled"
        :data-save="h.position === 'start' ? '' : undefined" @click="h.action()"
      >
        <img :src="glyphUrl(hintFamily, h.position)!" alt="" class="size-6" />
        <img v-if="h.also" :src="glyphUrl(hintFamily, h.also)!" alt="" class="-ml-1 size-6" />
        {{ h.label }}
      </button>
    </footer>

    <div v-else class="flex flex-wrap items-center gap-2">
      <span class="flex flex-wrap items-center gap-3 text-xs text-base-content/60">
        <span v-for="h in hints.filter(x => ['Joueur', 'Choisir', 'Valider'].includes(x.label))" :key="h.label" class="flex items-center gap-1">
          <img :src="glyphUrl(hintFamily, h.position)!" alt="" class="size-5" />
          <img v-if="h.also" :src="glyphUrl(hintFamily, h.also)!" alt="" class="-ml-1 size-5" />
          {{ h.label }}
        </span>
      </span>
      <span class="ml-auto" />
      <button v-if="tab === null || ownLayout" type="button" data-nav class="btn btn-ghost btn-sm gap-1" @click="resetTab">
        <RotateCcw class="size-4" /> {{ tab === null ? 'Par défaut' : 'Reprendre la disposition commune' }}
      </button>
      <button type="button" data-nav class="btn btn-ghost btn-sm" :disabled="!changed" @click="undo">Annuler</button>
      <button type="button" data-nav class="btn btn-primary btn-sm" :disabled="!changed || !allValid" data-save @click="save">Valider</button>
    </div>
  </div>
</template>
