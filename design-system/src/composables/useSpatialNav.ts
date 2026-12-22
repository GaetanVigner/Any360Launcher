import { onBeforeUnmount, onMounted, type Ref } from 'vue'
import { isMirroredPadKey } from './padActivity'

export type Direction = 'up' | 'down' | 'left' | 'right'

const keyToDirection: Record<string, Direction> = {
  ArrowUp: 'up',
  ArrowDown: 'down',
  ArrowLeft: 'left',
  ArrowRight: 'right',
}

/**
 * Moves focus between the `[data-nav]` elements under `root` by geometry —
 * the element nearest in the pressed direction — the way a TV/console UI
 * does, rather than in DOM tab order. Arrow keys drive it directly; the
 * gamepad composable calls `move` for the D-pad and stick.
 *
 * Every component marks its focus stops with `data-nav`; nothing else is
 * needed for a screen to be navigable with a controller.
 *
 * Columns: a container marked `data-nav-group` (a window's menu, its
 * content) keeps up / down inside it — at its end focus stays —; left /
 * right cross to the next one. B / Escape inside a group marked
 * `data-nav-back="<group>"` goes back to that group (its `aria-current` stop,
 * else its first) instead of closing the window: one step back at a time.
 */
export interface SpatialNavOptions {
  onBack?: () => void
  /**
   * Where focus lands when nothing is focused yet (first press, or after the
   * focused element went away): a screen's central item — Big Picture's
   * selected game card — rather than the first stop in DOM order.
   */
  start?: () => HTMLElement | null | undefined
}

/**
 * Steps a slider (input type=range) or a list (select) by one in `delta`'s direction and fires the events a change by
 * hand fires (input, change). False for any other element, or at the end of its range (focus may then move on).
 */
export function adjust(el: HTMLElement, delta: 1 | -1): boolean {
  if (el instanceof HTMLInputElement && el.type === 'range') {
    const before = el.value
    if (delta > 0) el.stepUp()
    else el.stepDown()
    if (el.value === before) return false
    el.dispatchEvent(new Event('input', { bubbles: true }))
    el.dispatchEvent(new Event('change', { bubbles: true }))
    return true
  }
  if (el instanceof HTMLSelectElement) {
    const next = el.selectedIndex + delta
    if (next < 0 || next >= el.options.length) return false
    el.selectedIndex = next
    el.dispatchEvent(new Event('input', { bubbles: true }))
    el.dispatchEvent(new Event('change', { bubbles: true }))
    return true
  }
  return false
}

export function useSpatialNav(root: Ref<HTMLElement | null>, options: SpatialNavOptions = {}) {
  /**
   * An open modal (options window, add-game dialog…) takes over: focus moves
   * only inside it, wherever it sits in the page, as a controller user expects.
   */
  function openModal(): HTMLDialogElement | null {
    return [...document.querySelectorAll<HTMLDialogElement>('dialog[open]')].at(-1) ?? null
  }

  function candidates(): HTMLElement[] {
    const scope = openModal() ?? root.value
    return [...(scope?.querySelectorAll<HTMLElement>('[data-nav]:not([disabled])') ?? [])]
      .filter(el => el.offsetParent !== null)
  }

  /** B / Escape: back to the column this one returns to, else closes the open modal, else leaves the screen. */
  function back() {
    const modal = openModal()
    const current = document.activeElement as HTMLElement | null
    const to = current?.closest<HTMLElement>('[data-nav-back]')?.dataset.navBack
    const scope: ParentNode = modal ?? root.value ?? document
    const group = to ? scope.querySelector<HTMLElement>(`[data-nav-group="${to}"]`) : null
    const stops = group ? [...group.querySelectorAll<HTMLElement>('[data-nav]:not([disabled])')] : []
    const target = stops.find(el => el.getAttribute('aria-current') === 'true' || el.getAttribute('aria-current') === 'page') ?? stops[0]
    if (target) {
      target.focus({ preventScroll: false })
    } else if (modal) {
      modal.close()
    } else {
      options.onBack?.()
    }
  }

  function focusFirst() {
    const all = candidates()
    const start = openModal() ? undefined : options.start?.()
    ;(start && all.includes(start) ? start : all[0])?.focus({ preventScroll: false })
  }

  function move(direction: Direction): boolean {
    const all = candidates()
    const current = document.activeElement as HTMLElement | null
    // Left / right on a slider or a list change its value, as on a console's settings, rather than leave it.
    if (current && all.includes(current) && (direction === 'left' || direction === 'right') && adjust(current, direction === 'right' ? 1 : -1)) {
      return true
    }

    if (!current || !all.includes(current)) {
      focusFirst()
      return true
    }

    const from = current.getBoundingClientRect()
    const fx = from.left + from.width / 2
    const fy = from.top + from.height / 2

    // Up / down stay in the current column (data-nav-group): at its end, focus stays (left / right change column).
    const column = direction === 'up' || direction === 'down' ? current.closest('[data-nav-group]') : null
    const ahead = (el: HTMLElement) => {
      const r = el.getBoundingClientRect()
      return direction === 'up' ? r.top + r.height / 2 < fy - 1 : r.top + r.height / 2 > fy + 1
    }
    const inColumn = column ? all.filter(el => el !== current && column.contains(el) && ahead(el)) : []
    const pool = column ? inColumn : all

    let best: HTMLElement | undefined
    let bestScore = Number.POSITIVE_INFINITY
    for (const el of pool) {
      if (el === current) {
        continue
      }

      const r = el.getBoundingClientRect()
      const dx = r.left + r.width / 2 - fx
      const dy = r.top + r.height / 2 - fy
      const along = direction === 'left' ? -dx : direction === 'right' ? dx : direction === 'up' ? -dy : dy
      const across = direction === 'left' || direction === 'right' ? Math.abs(dy) : Math.abs(dx)
      if (along <= 1) {
        continue
      }

      // Straight ahead beats diagonal: staying on the same row or column is
      // what a player expects when pressing a direction.
      const score = along + across * 2.5
      if (score < bestScore) {
        bestScore = score
        best = el
      }
    }

    if (!best) {
      return false
    }

    best.focus({ preventScroll: true })
    best.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: 'smooth' })
    return true
  }

  function onKeydown(event: KeyboardEvent) {
    // Steam's keyboard mirror of a controller press already handled through the Gamepad API: drop it, default
    // action included (Enter clicking again, Escape closing a window).
    if (isMirroredPadKey(event)) {
      event.preventDefault()
      event.stopImmediatePropagation()
      return
    }
    const direction = keyToDirection[event.key]
    if (direction) {
      // Text fields keep their own left/right.
      const typing = ['INPUT', 'SELECT'].includes((event.target as HTMLElement | null)?.tagName ?? '')
      if (typing && (direction === 'left' || direction === 'right')) {
        return
      }

      if (move(direction)) {
        event.preventDefault()
      }
    } else if (event.key === 'Escape' || event.key === 'Backspace' && !(event.target instanceof HTMLInputElement)) {
      back()
    }
  }

  // Capture: before any other handler of the page sees a mirrored key.
  onMounted(() => window.addEventListener('keydown', onKeydown, true))
  onBeforeUnmount(() => window.removeEventListener('keydown', onKeydown, true))

  return { move, focusFirst, back }
}
