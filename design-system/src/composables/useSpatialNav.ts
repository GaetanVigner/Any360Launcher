import { nextTick, onBeforeUnmount, onMounted, type Ref } from 'vue'
import { isMirroredPadKey } from './padActivity'

export type Direction = 'up' | 'down' | 'left' | 'right'

const keyToDirection: Record<string, Direction> = {
  ArrowUp: 'up',
  ArrowDown: 'down',
  ArrowLeft: 'left',
  ArrowRight: 'right',
}

/**
 * Controller navigation, like a video game's menus: layers, and inside a
 * layer, lines one under the other. Nothing depends on where things are on
 * screen, only on their order, so a press always does the same thing.
 *
 * - **Line**: what up / down go through, one at a time. A focus stop
 *   (`data-nav`) is a line of its own; a container marked `data-nav-line` (a
 *   shelf, a button bar) is one line whose stops left / right go through.
 *   Going back to such a line returns to the stop it was left on, so right
 *   then left, or down then up, ends where it started.
 * - **Setting** (`data-nav-row`, a line): focus stays on the whole row. Left /
 *   right change its value (slider, list, switch), A switches it, goes to a
 *   list's next value or presses its button; X presses its
 *   `data-nav-secondary` (back to the global value). A row with more to it (a
 *   text field, several buttons, `data-nav-row="enter"`) is a layer: A
 *   enters it, B comes out.
 * - **Layer**: an open window, or a container marked `data-nav-layer`. A on a
 *   stop marked `data-nav-enter="<layer>"` enters that layer; the only way
 *   out is B, back to the layer named by `data-nav-back` (its `aria-current`
 *   stop), else closing the window, else `onBack` for the screen itself.
 */
export interface SpatialNavOptions {
  /** B on the screen's own layer. A top screen (Big Picture) must not leave from here. */
  onBack?: () => void
  /**
   * Where focus lands when nothing is focused yet: a screen's central item —
   * Big Picture's selected game card — rather than its first line.
   */
  start?: () => HTMLElement | null | undefined
}

const STOP = '[data-nav]:not([disabled]), [data-nav-row]'
const TEXT_TYPES = new Set(['text', 'search', 'url', 'email', 'password', 'number', 'tel'])

const isTextField = (el: Element | null): boolean =>
  el instanceof HTMLTextAreaElement || (el instanceof HTMLInputElement && TEXT_TYPES.has(el.type))

function fireChange(el: HTMLElement) {
  el.dispatchEvent(new Event('input', { bubbles: true }))
  el.dispatchEvent(new Event('change', { bubbles: true }))
}

/**
 * Changes a setting by one step in `delta`'s direction and fires the events a change by hand fires: a slider
 * (input type=range), a list (select), a switch (checkbox: right on, left off). False for any other element, or at the
 * end of its range.
 */
export function adjust(el: HTMLElement, delta: 1 | -1): boolean {
  if (el instanceof HTMLInputElement && el.type === 'range') {
    const before = el.value
    if (delta > 0) el.stepUp()
    else el.stepDown()
    if (el.value === before) return false
    fireChange(el)
    return true
  }
  if (el instanceof HTMLSelectElement) {
    const next = el.selectedIndex + delta
    if (next < 0 || next >= el.options.length) return false
    el.selectedIndex = next
    fireChange(el)
    return true
  }
  if (el instanceof HTMLInputElement && el.type === 'checkbox') {
    if (el.checked === delta > 0) return false
    el.click()
    return true
  }
  return false
}

export function useSpatialNav(root: Ref<HTMLElement | null>, options: SpatialNavOptions = {}) {
  /** The stop each line was left on. */
  const left = new WeakMap<Element, HTMLElement>()
  /** The last row focus was in: where it comes back when what it was on goes away (a button replaced by a progress bar). */
  let lastRow: HTMLElement | null = null

  /** The open window on top, if any: focus moves only inside it, wherever it sits in the page. */
  function openModal(): HTMLDialogElement | null {
    return [...document.querySelectorAll<HTMLDialogElement>('dialog[open]')].at(-1) ?? null
  }

  const visible = (el: HTMLElement) => el.offsetParent !== null
  const scope = (): HTMLElement | null => openModal() ?? root.value
  const inScope = (el: Element | null | undefined): el is HTMLElement => !!el && !!scope()?.contains(el)

  /** The row or named layer an element sits in, within the screen or window; null: the screen's or window's own layer. */
  function layerOf(el: HTMLElement): HTMLElement | null {
    const layer = el.parentElement?.closest<HTMLElement>('[data-nav-row], [data-nav-layer], dialog') ?? null
    return layer && layer !== scope() && inScope(layer) ? layer : null
  }

  function stopsIn(layer: HTMLElement | null): HTMLElement[] {
    const all = [...((layer ?? scope())?.querySelectorAll<HTMLElement>(STOP) ?? [])]
    return all.filter(el => layerOf(el) === layer && visible(el))
  }

  /** The layer's lines, top to bottom: each its stops, left to right. */
  function linesIn(layer: HTMLElement | null): { box: Element; stops: HTMLElement[] }[] {
    const lines = new Map<Element, HTMLElement[]>()
    for (const el of stopsIn(layer)) {
      const container = el.closest('[data-nav-line]')
      const box = container && (layer ?? scope())?.contains(container) ? container : el
      lines.set(box, [...(lines.get(box) ?? []), el])
    }
    return [...lines].map(([box, stops]) => ({ box, stops }))
  }

  const isCurrent = (el: HTMLElement) => ['true', 'page'].includes(el.getAttribute('aria-current') ?? '')

  function focusOn(el: HTMLElement | undefined | null): boolean {
    if (!el) return false
    el.focus({ preventScroll: true })
    el.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: 'smooth' })
    lastRow = el.closest<HTMLElement>('[data-nav-row]')
    return true
  }

  const firstOf = (layer: HTMLElement | null) => {
    const stops = stopsIn(layer)
    return stops.find(isCurrent) ?? stops[0]
  }

  /** The focused stop, or null when focus is nowhere the controller can be. */
  function current(): HTMLElement | null {
    const el = document.activeElement as HTMLElement | null
    return inScope(el) && el.matches(STOP) && visible(el) ? el : null
  }

  function focusFirst() {
    if (lastRow?.isConnected && inScope(lastRow) && visible(lastRow)) {
      focusOn(lastRow)
      return
    }
    const start = openModal() ? undefined : options.start?.()
    if (inScope(start) && visible(start)) {
      focusOn(start)
      return
    }
    // A window made of named layers starts in its first one.
    focusOn(firstOf(null) ?? firstOf(scope()?.querySelector<HTMLElement>('[data-nav-layer]') ?? null))
  }

  /** Enters the layer named `name` (its current stop, else its first line). False when it has nothing to focus. */
  function enter(name: string): boolean {
    const layer = scope()?.querySelector<HTMLElement>(`[data-nav-layer="${name}"]`)
    return !!layer && focusOn(firstOf(layer))
  }

  const controlsOf = (row: HTMLElement) => stopsIn(row)

  function move(direction: Direction): boolean {
    const el = current()
    if (!el) {
      focusFirst()
      return true
    }

    const horizontal = direction === 'left' || direction === 'right'
    const delta = direction === 'right' || direction === 'down' ? 1 : -1
    const isRow = el.hasAttribute('data-nav-row')
    if (horizontal && (isRow || el.matches('input[type="range"], select, input[type="checkbox"]'))) {
      // A setting: its value changes, or nothing moves.
      const target = isRow ? controlsOf(el).find(c => c.matches('input[type="range"], select, input[type="checkbox"]')) : el
      return !!target && el.getAttribute('data-nav-row') !== 'enter' && adjust(target, delta)
    }

    const layer = layerOf(el)
    const lines = linesIn(layer)
    const at = lines.findIndex(line => line.stops.includes(el))
    if (horizontal) {
      const stops = lines[at]?.stops ?? []
      return focusOn(stops[stops.indexOf(el) + delta])
    }
    const line = lines[at + delta]
    if (at < 0 || !line) return false
    left.set(lines[at]!.box, el)
    const remembered = left.get(line.box)
    return focusOn(remembered && line.stops.includes(remembered) ? remembered : line.stops.find(isCurrent) ?? line.stops[0])
  }

  /** A: enters what is under the focused stop, or activates it. */
  function confirm() {
    const el = current()
    if (!el) {
      focusFirst()
      return
    }
    if (el.hasAttribute('data-nav-row')) {
      const controls = controlsOf(el)
      const primary = controls.find(c => c.hasAttribute('data-nav-primary')) ?? (controls.length === 1 ? controls[0] : undefined)
      if (el.getAttribute('data-nav-row') === 'enter' || !primary || isTextField(primary)) {
        focusOn(controls.find(isCurrent) ?? controls[0])
      } else if (primary instanceof HTMLSelectElement) {
        // The next value, back to the first after the last.
        if (!adjust(primary, 1) && primary.options.length > 1) {
          primary.selectedIndex = 0
          fireChange(primary)
        }
      } else if (!primary.matches('input[type="range"]')) {
        primary.click()
      }
      return
    }
    if (isTextField(el)) {
      back() // done typing
      return
    }
    el.click()
    const into = el.dataset.navEnter
    if (into) {
      void nextTick(() => enter(into))
    }
  }

  /** B: out of the layer focus is in, one at a time. */
  function back() {
    const modal = openModal()
    const el = document.activeElement as HTMLElement | null
    const layer = inScope(el) ? layerOf(el) : null
    if (layer?.hasAttribute('data-nav-row')) {
      focusOn(layer)
      return
    }
    if (layer?.dataset.navBack && enter(layer.dataset.navBack)) {
      return
    }
    lastRow = null
    if (modal) {
      modal.close()
    } else {
      options.onBack?.()
    }
  }

  /** X: the focused row's second action. True when a window is open: X is then never the screen's behind it. */
  function secondary(): boolean {
    const row = (document.activeElement as HTMLElement | null)?.closest<HTMLElement>('[data-nav-row]')
    const button = inScope(row) ? row.querySelector<HTMLElement>('[data-nav-secondary]:not([disabled])') : null
    button?.click()
    if (button) focusOn(row)
    return !!button || !!openModal()
  }

  function onKeydown(event: KeyboardEvent) {
    // Steam's keyboard mirror of a controller press already handled through the Gamepad API: drop it, default
    // action included (Enter clicking again, Escape closing a window).
    if (isMirroredPadKey(event)) {
      event.preventDefault()
      event.stopImmediatePropagation()
      return
    }
    const typing = isTextField(event.target as Element | null)
    const direction = keyToDirection[event.key]
    if (direction) {
      // A text field keeps its own left / right.
      if (typing && (direction === 'left' || direction === 'right')) {
        return
      }
      event.preventDefault()
      move(direction)
    } else if (event.key === 'Enter') {
      event.preventDefault()
      if (!event.repeat) confirm()
    } else if (event.key === 'Escape' || (event.key === 'Backspace' && !typing)) {
      // Its default would also close the open window: two layers for one press.
      event.preventDefault()
      if (!event.repeat) back()
    }
  }

  // A window that opens takes the focus on its first line, not on whatever the browser finds first.
  const windows = new MutationObserver(records => {
    if (records.some(r => r.target instanceof HTMLDialogElement && r.target === openModal())) {
      lastRow = null
      if (!current()) focusFirst()
    }
  })

  // Capture: before any other handler of the page sees a mirrored key.
  onMounted(() => {
    window.addEventListener('keydown', onKeydown, true)
    windows.observe(document.body, { subtree: true, attributes: true, attributeFilter: ['open'] })
  })
  onBeforeUnmount(() => {
    window.removeEventListener('keydown', onKeydown, true)
    windows.disconnect()
  })

  return { move, confirm, back, secondary, enter, focusFirst }
}
