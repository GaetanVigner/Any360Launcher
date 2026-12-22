<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { Gamepad2, Keyboard as KeyboardIcon, RotateCcw, TriangleAlert } from 'lucide-vue-next'
import { getOptions, notify, setOption } from '@any360/launcher'
import { adjust, isMirroredPadKey } from '@any360/ui'
import ControllerDiagram from './ControllerDiagram.vue'
import { tr } from './i18n'
import { ANCHORS, VIEWBOX } from './anchors'
import { glyphUrl, POSITION_NAMES } from './glyphs'
import {
  duplicates, identity, layoutOf, PLAYERS, POSITIONS, readLayouts, TARGETS, valid, writeLayouts,
  type Layout, type Layouts, type Position, type Target,
} from './layout'
import {
  defaultKeyboard, KEY_TARGETS, keyDuplicates, keyName, mouseName, sourceLabel, type Keyboard, type KeySource, type KeyTarget,
} from './keyboard'
import { FAMILY_NAMES, usePads, type Direction, type Family } from './pads'
import { playerColor, PLAYER_COLOR_NAMES, rumble } from './players'

/**
 * The remap page: the Xbox 360 controller the title reads, its controls in two columns with a line from the selected
 * one to its place on the drawing (Steam's controller configuration does the same), each showing what does it on the
 * player's device. Choose a control (A on an Xbox pad, X on a PlayStation one, A on a Switch one, a click, Enter),
 * then press what should do it: a button of the pad that chose it (or of any pad, or one of the list, when chosen with
 * the mouse or keyboard); on the keyboard tab, a key or a mouse button. Controls sharing a button or key are shown in
 * red and nothing can be saved until each has its own. Every pad moves through the page with its D-pad or left stick.
 *
 * Tabs: the layout all players share, one per split-screen player (their own layout, or the shared one), and the
 * keyboard and mouse (the player it plays, its keys, mouse look). The page opens on the player of the first pad used;
 * LB / RB change tab. Saved as the "inputBindings" and "keyboardPlayer" options, globally or for one game (then
 * "Personnalisé", with a way back to the global layout).
 */
const props = defineProps<{ game?: { id: string; title?: string }; fullscreen?: boolean }>()
const emit = defineEmits<{ close: [] }>()

type Tab = number | null
type Device = 'pad' | 'keyboard'

const root = ref<HTMLElement | null>(null)
const area = ref<HTMLElement | null>(null)

const value = ref<string | null>(null)
const globalValue = ref<string | null>(null)
const overridden = ref(false)
const saved = ref<Layouts>(readLayouts(null))
const draft = ref<Layouts>(readLayouts(null))
/** The keyboard's player: "1" to "4", "0" none, "" the runtime's own (the keyboard on the first player). */
const keyboardPlayer = ref('')
const savedKeyboardPlayer = ref('')
const tab = ref<Tab>(null)
/** On the page of the player who has the keyboard: which of their devices is shown. */
const device = ref<Device>('pad')
const selected = ref<KeyTarget>('a')
const lastFamily = ref<Family>('xbox360')

async function load() {
  try {
    const options = await getOptions(props.game?.id)
    globalValue.value = options.global.inputBindings ?? null
    overridden.value = !!props.game && ('inputBindings' in options.overrides || 'keyboardPlayer' in options.overrides)
    value.value = (props.game ? options.overrides.inputBindings : undefined) ?? globalValue.value
    savedKeyboardPlayer.value = (props.game ? options.overrides.keyboardPlayer : undefined) ?? options.global.keyboardPlayer ?? ''
  } catch {
    value.value = null
    savedKeyboardPlayer.value = ''
  }

  saved.value = readLayouts(value.value)
  draft.value = readLayouts(value.value)
  keyboardPlayer.value = savedKeyboardPlayer.value
}
watch(() => props.game?.id, load, { immediate: true })

const padTab = computed<number | null>(() => tab.value)
/** The player this page shows has the keyboard. */
const hasKeyboard = computed(() => padTab.value !== null && padTab.value === keyboardPlays.value)
const isKeyboard = computed(() => hasKeyboard.value && device.value === 'keyboard')
const layout = computed<Layout>(() => layoutOf(draft.value, padTab.value))
const keyboard = computed<Keyboard>(() => draft.value.keyboard ?? defaultKeyboard())
const ownLayout = computed(() => padTab.value !== null && draft.value.players[padTab.value] !== null)
const errors = computed<Set<string>>(() => (isKeyboard.value ? keyDuplicates(keyboard.value.layout) : duplicates(layout.value)))
const keyboardValid = computed(() => keyDuplicates(keyboard.value.layout).size === 0)
const allValid = computed(() => valid(draft.value) && keyboardValid.value)
const changed = computed(() =>
  JSON.stringify(draft.value) !== JSON.stringify(saved.value) || keyboardPlayer.value !== savedKeyboardPlayer.value)
const tabErrors = computed<Tab[]>(() => [
  // A player with the shared layout shares its problems: only the shared tab and players' own layouts are flagged.
  ...[null, ...Array.from({ length: PLAYERS }, (_, i) => i)]
    .filter(t => (t === null || draft.value.players[t]) && duplicates(layoutOf(draft.value, t)).size > 0),
  ...(keyboardValid.value || keyboardPlays.value === null ? [] : [keyboardPlays.value]),
].filter(t => t !== tab.value))

// --- The entries of the current tab -------------------------------------------------------------------------------

interface Entry {
  id: KeyTarget
  label: string
  side: 'left' | 'right'
  anchor: Target
  /** The Xbox 360 control's own glyph. */
  own: string | null
  /** What does it now: image, name. */
  bound: string | null
  boundName: string
}

const entries = computed<Entry[]>(() => isKeyboard.value
  ? KEY_TARGETS.map(t => {
    const source = keyboard.value.layout[t.id]
    return { ...t, own: glyphUrl('xbox360', t.glyph), bound: glyphUrl('keyboard_mouse', source), boundName: sourceLabel(source) }
  })
  : TARGETS.map(t => ({
    id: t.id, label: t.label, side: t.side, anchor: t.id, own: glyphUrl('xbox360', t.own),
    bound: glyphUrl(family.value, layout.value[t.id]), boundName: POSITION_NAMES[layout.value[t.id]],
  })))
const left = computed(() => entries.value.filter(e => e.side === 'left'))
const right = computed(() => entries.value.filter(e => e.side === 'right'))
const anchorOf = (id: KeyTarget): Target => entries.value.find(e => e.id === id)?.anchor ?? 'a'
const diagramErrors = computed(() => new Set([...errors.value].map(id => anchorOf(id as KeyTarget))))

// --- Pads ------------------------------------------------------------------------------------------------------------

/** Choosing what does a control: which control, from which pad (null: any), until when. */
const capture = ref<{ target: KeyTarget; pad: number | null; until: number } | null>(null)
let captureTimer: number | undefined
const CAPTURE_MS = 6000

const padOf = (player: Tab) => (player === null ? undefined : pads.value.find(p => p.player === player))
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
      // A keyboard control takes a key or a mouse button: a pad's back button cancels.
      if (isKeyboard.value) {
        if (meaning === 'back') cancelCapture()
      } else if (capture.value.pad === null || capture.value.pad === pad.index) {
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
function selectTab(next: Tab) {
  tab.value = next
  // A player with the keyboard and no pad: their keyboard.
  device.value = next !== null && next === keyboardPlays.value && !padOf(next) ? 'keyboard' : 'pad'
  if (!entries.value.some(e => e.id === selected.value)) selected.value = 'a'
  const pad = padOf(next)
  if (pad) rumble(pad.index)
}

const TAB_ORDER: Tab[] = [null, ...Array.from({ length: PLAYERS }, (_, i) => i)]

function cycleTab(delta: number) {
  selectTab(TAB_ORDER[(TAB_ORDER.indexOf(tab.value) + delta + TAB_ORDER.length) % TAB_ORDER.length] ?? null)
}

/**
 * The keyboard's player as a number (0 for the first), or null when it plays none ("0", or unset: left to the game,
 * whose runtime keeps the keyboard off unless its own settings turn it on).
 */
const keyboardPlays = computed<number | null>(() => {
  const n = Number(keyboardPlayer.value || '0')
  return n >= 1 && n <= PLAYERS ? n - 1 : null
})
const colorOf = (t: Tab) => playerColor(t)
const accent = computed(() => colorOf(tab.value))
const lit = computed(() => padTab.value)

/** The keyboard and mouse join the shown player, as a new pad would (taken from another player if it had them). */
function joinKeyboard() {
  if (padTab.value === null) return
  keyboardPlayer.value = String(padTab.value + 1)
  device.value = 'keyboard'
}

function leaveKeyboard() {
  keyboardPlayer.value = '0'
  device.value = 'pad'
}

// Pad and keyboard entries differ (the keyboard adds the sticks' directions): keep a selection that exists.
watch(entries, list => {
  if (!list.some(e => e.id === selected.value)) selected.value = 'a'
})

// --- Focus and the line -------------------------------------------------------------------------------------------

function inPage(): boolean {
  const active = document.activeElement
  return !!root.value && (!active || active === document.body || root.value.contains(active))
}

function stops(): HTMLElement[] {
  return [...(root.value?.querySelectorAll<HTMLElement>('[data-nav]:not([disabled])') ?? [])]
}

/** The page's lines, top to bottom: the bars (data-nav-line), then the controls, a left and a right one per line. */
function lines(): (HTMLElement | undefined)[][] {
  const all = stops()
  const bars = new Map<Element, HTMLElement[]>()
  for (const el of all.filter(s => !s.dataset.target)) {
    const box = el.closest('[data-nav-line]') ?? el
    bars.set(box, [...(bars.get(box) ?? []), el])
  }
  const target = (id?: string) => all.find(el => id !== undefined && el.dataset.target === id)
  const pairs = Array.from({ length: Math.max(left.value.length, right.value.length) }, (_, i) => [target(left.value[i]?.id), target(right.value[i]?.id)])
  const list = [...bars.values()]
  // The desktop page has one more bar under the controls.
  const under = props.fullscreen ? [] : list.filter(([el]) => el!.closest('[data-actions]'))
  return [...list.filter(l => !under.includes(l)), ...pairs, ...under]
}

/** Up / down change line, one at a time; left / right move along it, or change a slider. Never by what looks nearest. */
function move(direction: Direction) {
  const current = document.activeElement as HTMLElement | null
  const all = lines()
  const at = all.findIndex(line => !!current && line.includes(current))
  if (!current || at < 0) {
    root.value?.querySelector<HTMLElement>(`[data-target="${selected.value}"]`)?.focus()
    return
  }

  const delta = direction === 'right' || direction === 'down' ? 1 : -1
  const place = all[at]!.indexOf(current)
  let next: HTMLElement | undefined
  if (direction === 'left' || direction === 'right') {
    if (current.matches('input[type="range"]')) {
      adjust(current, delta)
      return
    }
    next = all[at]![place + delta]
  } else {
    // Among the controls, the same column; onto a bar, what is chosen there.
    for (let i = at + delta; i >= 0 && i < all.length && !next; i += delta) {
      const line = all[i]!
      next = line.some(el => el?.dataset.target)
        ? line[current.dataset.target ? place : 0]
        : line.find(el => el?.getAttribute('aria-selected') === 'true' || el?.getAttribute('aria-checked') === 'true') ?? line[0]
    }
  }
  next?.focus()
  next?.scrollIntoView({ block: 'nearest' })
}

function onFocusIn(event: FocusEvent) {
  const target = (event.target as HTMLElement).closest<HTMLElement>('[data-target]')?.dataset.target as KeyTarget | undefined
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
  const anchor = ANCHORS[anchorOf(selected.value)]
  const ax = ox + anchor.x * scale
  const ay = oy + anchor.y * scale
  const onLeft = entries.value.find(e => e.id === selected.value)?.side === 'left'
  const sx = (onLeft ? entry.right : entry.left) - box.left
  const sy = entry.top + entry.height / 2 - box.top
  const ex = ax + (onLeft ? -1 : 1) * anchor.r * scale
  const elbow = sx + (ex - sx) * 0.35
  line.value = `M${sx},${sy} L${elbow},${sy} L${ex},${ay}`
}

let resize: ResizeObserver | undefined
onMounted(() => {
  resize = new ResizeObserver(() => drawLine())
  if (area.value) resize.observe(area.value)
  window.addEventListener('keydown', onKey, true)
  void nextTick(drawLine)
  // The controller starts on a control: its first press already moves.
  if (props.fullscreen) void nextTick(() => root.value?.querySelector<HTMLElement>(`[data-target="${selected.value}"]`)?.focus())
})
onBeforeUnmount(() => {
  resize?.disconnect()
  window.removeEventListener('keydown', onKey, true)
  window.clearTimeout(captureTimer)
})
watch([selected, tab, () => props.fullscreen], () => nextTick(drawLine))

// --- Choosing a button, key or mouse button -----------------------------------------------------------------------

function choose(target: KeyTarget) {
  selected.value = target
  capture.value = { target, pad: choosingPad, until: Date.now() + CAPTURE_MS }
  window.clearTimeout(captureTimer)
  captureTimer = window.setTimeout(() => (capture.value = null), CAPTURE_MS)
}

function finish(): KeyTarget | null {
  const target = capture.value?.target ?? null
  capture.value = null
  window.clearTimeout(captureTimer)
  if (target) void nextTick(() => root.value?.querySelector<HTMLElement>(`[data-target="${target}"]`)?.focus())
  return target
}

function assign(position: Position) {
  const target = finish() as Target | null
  if (!target) return
  if (padTab.value === null) {
    draft.value.shared = { ...draft.value.shared, [target]: position }
  } else {
    draft.value.players[padTab.value] = { ...layoutOf(draft.value, padTab.value), [target]: position }
  }
}


function assignKey(source: KeySource) {
  const target = finish()
  if (!target) return
  draft.value.keyboard = { ...keyboard.value, layout: { ...keyboard.value.layout, [target]: source } }
}

function cancelCapture() {
  finish()
}

/** A mouse button pressed in the capture zone binds it (the click that chose the control is over by then). */
function onCaptureMouse(event: MouseEvent) {
  const source = mouseName(event.button)
  if (source && capture.value && isKeyboard.value) {
    event.preventDefault()
    assignKey(source)
  }
}

function setKeyboard(change: Partial<Keyboard>) {
  draft.value.keyboard = { ...keyboard.value, ...change }
}

/**
 * Échap cancels a choice (and only that: the window around stays open); on the keyboard tab any other key is the
 * choice. Outside a choice the arrows move inside the page.
 */
function onKey(event: KeyboardEvent) {
  if (capture.value) {
    event.preventDefault()
    event.stopImmediatePropagation()
    if (event.key === 'Escape') {
      cancelCapture()
    } else if (isKeyboard.value) {
      const source = keyName(event)
      if (source) assignKey(source)
    }
    return
  }

  // Steam's keyboard mirror of a controller press already handled: dropped, default action included.
  if (isMirroredPadKey(event)) {
    event.preventDefault()
    event.stopImmediatePropagation()
    return
  }

  if (event.key === 'Escape' && props.fullscreen) {
    event.preventDefault()
    leave()
    return
  }

  const direction = ({ ArrowUp: 'up', ArrowDown: 'down', ArrowLeft: 'left', ArrowRight: 'right' } as const)[event.key as 'ArrowUp']
  const typing = ['INPUT', 'SELECT'].includes((document.activeElement as HTMLElement | null)?.tagName ?? '')
  if (direction && root.value?.contains(document.activeElement) && !typing) {
    event.preventDefault()
    event.stopImmediatePropagation()
    move(direction)
  }
}

// --- Tabs and actions ---------------------------------------------------------------------------------------------

function resetTab() {
  if (isKeyboard.value) {
    draft.value.keyboard = defaultKeyboard()
  } else if (padTab.value === null) {
    draft.value.shared = identity()
  } else {
    draft.value.players[padTab.value] = null
  }
}

function undo() {
  draft.value = readLayouts(value.value)
  keyboardPlayer.value = savedKeyboardPlayer.value
  capture.value = null
}

async function save() {
  if (!allValid.value || !changed.value) return
  // A keyboard player plays the layout this page shows (the default one until changed).
  const layouts = keyboardPlays.value !== null ? { ...draft.value, keyboard: keyboard.value } : draft.value
  let next = writeLayouts(layouts, value.value)
  // A game going back to "every control on its own button" while the global layout moves some: say so explicitly.
  if (props.game && next === null && globalValue.value) {
    next = JSON.stringify({ version: 1, profiles: {} })
  }

  try {
    await setOption(props.game?.id, 'inputBindings', next)
    if (keyboardPlayer.value !== savedKeyboardPlayer.value) {
      await setOption(props.game?.id, 'keyboardPlayer', keyboardPlayer.value === '' ? null : keyboardPlayer.value)
    }
    await load()
    notify(tr('controls.saved'), 'success')
  } catch {
    notify(tr('controls.saveFailed'), 'error')
  }
}

async function useGlobal() {
  await setOption(props.game?.id, 'inputBindings', null)
  await setOption(props.game?.id, 'keyboardPlayer', null)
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
  { id: null as Tab, label: tr('controls.tabs.all'), short: tr('controls.tabs.allShort') },
  ...Array.from({ length: PLAYERS }, (_, i) => ({ id: i as Tab, label: tr('controls.tabs.player', { n: i + 1 }), short: `${i + 1}` })),
])

/** A tab's badge: ★ shared, the player's number, the keyboard's player. */
function badge(t: Tab): string {
  if (t === null) return '★'
  return String(t + 1)
}

/** A tab's second line in Big Picture. */
function subtitle(t: Tab): string {
  if (t === null) return tr('controls.tabs.shared')
  const pad = padOf(t)
  const keys = t === keyboardPlays.value
  return pad ? (keys ? tr('controls.tabs.padAndKeyboard', { pad: FAMILY_NAMES[pad.family] }) : FAMILY_NAMES[pad.family]) : keys ? tr('controls.tabs.keyboard') : tr('controls.tabs.noPad')
}

/** What the tab edits, in words. */
const scopeText = computed(() => {
  if (padTab.value === null) return tr('controls.scope.all')
  if (isKeyboard.value) {
    return tr('controls.scope.keyboard', { n: padTab.value + 1, color: PLAYER_COLOR_NAMES[padTab.value]! })
  }
  const params = { n: padTab.value + 1, color: PLAYER_COLOR_NAMES[padTab.value]! }
  return ownLayout.value ? tr('controls.scope.own', params) : tr('controls.scope.shared', params)
})

const resetLabel = computed(() => (isKeyboard.value || padTab.value === null ? tr('controls.actions.default') : tr('controls.actions.shared')))
const canReset = computed(() => isKeyboard.value || padTab.value === null || ownLayout.value)

const hints = computed(() => {
  const confirm = hintFamily.value === 'switch' ? 'east' : 'south'
  const back = hintFamily.value === 'switch' ? 'south' : 'east'
  return [
    { position: 'left_shoulder' as Position, also: 'right_shoulder' as Position, label: tr('controls.hints.tab'), action: () => cycleTab(1), disabled: false },
    { position: confirm as Position, label: tr('controls.hints.choose'), action: () => (document.activeElement as HTMLElement | null)?.click(), disabled: false },
    { position: 'north' as Position, label: resetLabel.value, action: resetTab, disabled: !canReset.value },
    { position: 'west' as Position, label: tr('controls.actions.undo'), action: undo, disabled: !changed.value },
    { position: back as Position, label: tr('controls.hints.back'), action: leave, disabled: false },
    { position: 'start' as Position, label: tr('controls.actions.save'), action: () => void save(), disabled: !changed.value || !allValid.value },
  ]
})

</script>

<template>
  <div
    ref="root" class="flex min-h-0 flex-col" :class="fullscreen ? 'h-full gap-4' : 'gap-3'"
    data-controls @focusin="onFocusIn"
  >
    <!-- Whose layout: players with their number and colour, and the keyboard (cards in Big Picture, tabs on the desktop). -->
    <div v-if="fullscreen" role="tablist" data-nav-line class="grid grid-cols-5 gap-3 px-10" data-players>
      <button
        v-for="t in tabs" :key="String(t.id)" type="button" role="tab" data-nav :aria-selected="tab === t.id"
        class="relative flex items-center gap-2.5 overflow-hidden rounded-box border-2 bg-base-200 py-2 pl-4 pr-3 text-left transition"
        :style="tab === t.id ? { borderColor: colorOf(t.id), background: `color-mix(in oklab, ${colorOf(t.id)} 22%, transparent)` } : { borderColor: 'transparent' }"
        @click="selectTab(t.id)"
      >
        <span class="absolute inset-y-0 left-0 w-1.5" :style="{ background: colorOf(t.id) }" />
        <span
          class="grid size-9 shrink-0 place-items-center rounded-full text-lg font-bold text-white"
          :style="{ background: colorOf(t.id) }"
        >{{ badge(t.id) }}</span>
        <span class="min-w-0">
          <span class="flex items-center gap-1.5 truncate font-semibold">{{ t.id === null ? tr('controls.tabs.allShort') : t.label }}<KeyboardIcon v-if="t.id !== null && t.id === keyboardPlays" class="size-4 text-base-content/70" :aria-label="tr('controls.tabs.withKeyboard')" /></span>
          <span class="block truncate text-xs text-base-content/60">{{ subtitle(t.id) }}</span>
        </span>
        <span v-if="t.id !== null && draft.players[t.id]" class="ml-auto size-2 shrink-0 rounded-full bg-base-content/70" :title="tr('controls.tabs.ownLayout')" />
        <TriangleAlert v-if="tabErrors.includes(t.id)" class="ml-auto size-5 shrink-0 text-error" :aria-label="tr('controls.duplicates')" />
      </button>
    </div>

    <div v-else class="flex flex-wrap items-center gap-2" data-nav-line>
      <div role="tablist" class="tabs tabs-box tabs-sm" data-players>
        <button
          v-for="t in tabs" :key="String(t.id)" type="button" role="tab" data-nav class="tab gap-1.5"
          :class="{ 'tab-active': tab === t.id }" :aria-selected="tab === t.id"
          :style="tab === t.id ? { boxShadow: `inset 0 -3px 0 ${colorOf(t.id)}` } : {}"
          @click="selectTab(t.id)"
        >
          <span class="grid size-5 place-items-center rounded-full text-[0.7rem] font-bold text-white" :style="{ background: colorOf(t.id) }">
            {{ badge(t.id) }}
          </span>
          {{ t.label }}
          <span v-if="t.id !== null && (padOf(t.id) || t.id === keyboardPlays)" class="text-xs text-base-content/60">{{ subtitle(t.id) }}</span>
          <TriangleAlert v-if="tabErrors.includes(t.id)" class="size-3.5 text-error" :aria-label="tr('controls.duplicates')" />
        </button>
      </div>
      <span v-if="game" class="badge" :class="overridden ? 'badge-primary' : 'badge-ghost'">{{ overridden ? tr('controls.custom') : tr('controls.global') }}</span>
      <button v-if="game && overridden" type="button" data-nav class="btn btn-ghost btn-xs" @click="useGlobal">{{ tr('controls.backToGlobal') }}</button>
    </div>

    <div class="flex min-h-0 flex-col" :class="fullscreen ? 'flex-1 gap-4 overflow-y-auto pb-4' : 'gap-3'">
    <p v-if="!isKeyboard || (fullscreen && game)" class="flex flex-wrap items-center gap-2 border-l-4 pl-3" :class="fullscreen ? 'mx-10 text-base' : 'text-sm'" :style="{ borderColor: accent }" data-scope>
      <span>{{ scopeText }}</span>
      <span v-if="!pads.length && !isKeyboard" class="text-base-content/60">{{ tr('controls.noPad') }}</span>
      <template v-if="fullscreen && game">
        <span class="badge ml-auto" :class="overridden ? 'badge-primary' : 'badge-ghost'">{{ overridden ? tr('controls.custom') : tr('controls.global') }}</span>
        <button v-if="overridden" type="button" data-nav class="btn btn-ghost btn-sm" @click="useGlobal">{{ tr('controls.backToGlobal') }}</button>
      </template>
    </p>

    <!-- A player's devices: their pad, and the keyboard and mouse joined like a new pad (with mouse look). -->
    <div v-if="padTab !== null" class="flex gap-x-5 gap-y-2 text-sm" :class="fullscreen ? 'mx-10 flex-col items-start' : 'flex-wrap items-center'" data-devices>
      <div v-if="hasKeyboard" class="join" data-nav-line role="radiogroup" :aria-label="tr('controls.devices.label')">
        <button
          type="button" role="radio" data-nav class="btn btn-sm join-item gap-1.5" :class="device === 'pad' ? 'btn-active' : 'btn-ghost'"
          :aria-checked="device === 'pad'" data-device="pad" @click="device = 'pad'"
        ><Gamepad2 class="size-4" aria-hidden="true" /> {{ tr('controls.devices.pad') }}</button>
        <button
          type="button" role="radio" data-nav class="btn btn-sm join-item gap-1.5" :class="device === 'keyboard' ? 'btn-active' : 'btn-ghost'"
          :aria-checked="device === 'keyboard'" data-device="keyboard" @click="device = 'keyboard'"
        ><KeyboardIcon class="size-4" aria-hidden="true" /> {{ tr('controls.devices.keyboard') }}</button>
      </div>
      <button v-if="!hasKeyboard" type="button" data-nav class="btn btn-sm btn-ghost gap-1.5" data-join-keyboard @click="joinKeyboard">
        <KeyboardIcon class="size-4" aria-hidden="true" /> {{ tr('controls.devices.join') }}
        <span v-if="keyboardPlays !== null" class="text-base-content/60">{{ tr('controls.devices.takenFrom', { n: keyboardPlays + 1 }) }}</span>
      </button>
      <template v-if="isKeyboard">
        <label class="flex items-center gap-2">
          <input
            type="checkbox" class="toggle toggle-sm" data-nav :checked="keyboard.mouseLook" data-mouse-look
            @change="setKeyboard({ mouseLook: ($event.target as HTMLInputElement).checked })"
          />
          {{ tr('controls.devices.mouseLook') }}
        </label>
        <label v-if="keyboard.mouseLook" class="flex items-center gap-2">
          {{ tr('controls.devices.sensitivity') }}
          <input
            type="range" class="range" :class="fullscreen ? 'range-lg w-96' : 'range-xs w-24'" min="0.25" max="3" step="0.25" data-nav :value="keyboard.sensitivity"
            @input="setKeyboard({ sensitivity: Number(($event.target as HTMLInputElement).value) })"
          />
          <span class="w-8 tabular-nums">{{ keyboard.sensitivity.toFixed(2) }}</span>
        </label>
      </template>
      <button v-if="hasKeyboard" type="button" data-nav class="btn btn-sm btn-ghost" :class="{ 'ml-auto': !fullscreen }" data-leave-keyboard @click="leaveKeyboard">
        {{ tr('controls.devices.leave') }}
      </button>
    </div>

    <div
      ref="area" class="relative grid items-center gap-4"
      :class="fullscreen ? 'grid-cols-[minmax(13rem,1fr)_minmax(0,2.6fr)_minmax(13rem,1fr)] px-10' : 'shrink-0 grid-cols-[minmax(11rem,1fr)_minmax(0,2.4fr)_minmax(11rem,1fr)]'"
    >
      <ul v-for="(column, side) in [left, right]" :key="side" class="flex flex-col" :class="[isKeyboard ? 'gap-0.5' : 'gap-1.5', side === 0 ? 'order-1' : 'order-3']">
        <li v-for="t in column" :key="t.id">
          <button
            type="button" data-nav :data-target="t.id"
            class="flex w-full items-center gap-2 rounded-box border-2 px-2.5 text-left text-sm transition-colors focus-visible:outline-none"
            :class="[errors.has(t.id) ? 'border-error bg-error/10 text-error' : selected === t.id ? '' : 'border-base-content/10 bg-base-200', side === 1 ? 'flex-row-reverse text-right' : '', isKeyboard ? 'py-0' : 'py-0.5']"
            :style="!errors.has(t.id) && selected === t.id ? { borderColor: accent, background: `color-mix(in oklab, ${accent} 18%, transparent)` } : {}"
            :aria-label="tr(errors.has(t.id) ? (isKeyboard ? 'controls.entry.keyTwice' : 'controls.entry.buttonTwice') : 'controls.entry.bound', { control: t.label, bound: t.boundName })"
            @click="choose(t.id)"
          >
            <img v-if="t.own" :src="t.own" alt="" class="shrink-0" :class="isKeyboard ? 'size-5' : 'size-6'" />
            <span class="min-w-0 flex-1 truncate font-medium">{{ t.label }}</span>
            <span v-if="capture?.target === t.id" class="loading loading-dots loading-xs" :aria-label="tr('controls.capture.waiting')" />
            <img v-else-if="t.bound" :src="t.bound" :alt="t.boundName" class="shrink-0" :class="isKeyboard ? 'size-6' : 'size-7'" data-bound />
            <kbd v-else class="kbd kbd-sm" data-bound>{{ t.boundName }}</kbd>
          </button>
        </li>
      </ul>

      <div class="order-2 flex h-full min-h-56 items-center">
        <ControllerDiagram :selected="anchorOf(selected)" :errors="diagramErrors" :accent="accent" :player="lit" />
      </div>

      <svg class="pointer-events-none absolute inset-0 h-full w-full overflow-visible" aria-hidden="true">
        <path v-if="line" :d="line" fill="none" stroke-width="2.5" :stroke="errors.has(selected) ? 'var(--color-error)' : accent" />
      </svg>
    </div>

    <div v-if="capture" class="flex flex-col gap-2 rounded-box border-2 bg-base-200 p-3" :class="fullscreen ? 'mx-10' : ''" :style="{ borderColor: accent }" role="status">
      <p class="text-sm">
        <span class="font-semibold">{{ entries.find(t => t.id === capture!.target)?.label }}</span>
        <template v-if="padTab !== null"> {{ tr('controls.capture.player', { n: padTab + 1 }) }}</template> :
        {{ tr(isKeyboard ? 'controls.capture.key' : capture.pad === null ? 'controls.capture.anyPad' : 'controls.capture.thisPad') }}
        <kbd class="kbd kbd-sm">{{ tr('controls.capture.escape') }}</kbd> {{ tr('controls.capture.cancels') }}
      </p>
      <div
        v-if="isKeyboard" class="grid h-16 place-items-center rounded-box border border-dashed border-base-content/30 text-sm text-base-content/60"
        data-mouse-zone @mousedown="onCaptureMouse" @contextmenu.prevent
      >{{ tr('controls.capture.mouseZone') }}</div>
      <div v-else class="flex flex-wrap gap-1">
        <button
          v-for="p in POSITIONS" :key="p" type="button" class="btn btn-ghost btn-square btn-sm" :title="POSITION_NAMES[p]"
          :aria-label="POSITION_NAMES[p]" data-position @click="assign(p)"
        >
          <img v-if="glyphUrl(family, p)" :src="glyphUrl(family, p)!" alt="" class="size-6" />
        </button>
      </div>
      <button type="button" class="btn btn-ghost btn-sm self-end" @click="cancelCapture">{{ tr('controls.actions.cancel') }}</button>
    </div>

    <div v-if="!allValid" role="alert" class="alert alert-error alert-soft py-2 text-sm" :class="fullscreen ? 'mx-10' : ''">
      <TriangleAlert class="size-4" />
      {{ tr('controls.duplicatesAlert') }}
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

    <div v-else class="flex flex-wrap items-center gap-2" data-nav-line data-actions>
      <span class="flex flex-wrap items-center gap-3 text-xs text-base-content/60">
        <span v-for="h in hints.filter(x => [tr('controls.hints.tab'), tr('controls.hints.choose'), tr('controls.actions.save')].includes(x.label))" :key="h.label" class="flex items-center gap-1">
          <img :src="glyphUrl(hintFamily, h.position)!" alt="" class="size-5" />
          <img v-if="h.also" :src="glyphUrl(hintFamily, h.also)!" alt="" class="-ml-1 size-5" />
          {{ h.label }}
        </span>
      </span>
      <span class="ml-auto" />
      <button v-if="canReset" type="button" data-nav class="btn btn-ghost btn-sm gap-1" @click="resetTab">
        <RotateCcw class="size-4" /> {{ isKeyboard || padTab === null ? tr('controls.actions.default') : tr('controls.actions.takeShared') }}
      </button>
      <button type="button" data-nav class="btn btn-ghost btn-sm" :disabled="!changed" @click="undo">{{ tr('controls.actions.undo') }}</button>
      <button type="button" data-nav class="btn btn-primary btn-sm" :disabled="!changed || !allValid" data-save @click="save">{{ tr('controls.actions.save') }}</button>
    </div>
  </div>
</template>
