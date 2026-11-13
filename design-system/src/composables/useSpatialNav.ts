import { onBeforeUnmount, onMounted, type Ref } from 'vue'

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

  /** B / Escape: closes the open modal first, otherwise leaves the screen. */
  function back() {
    const modal = openModal()
    if (modal) {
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
    if (!current || !all.includes(current)) {
      focusFirst()
      return true
    }

    const from = current.getBoundingClientRect()
    const fx = from.left + from.width / 2
    const fy = from.top + from.height / 2

    let best: HTMLElement | undefined
    let bestScore = Number.POSITIVE_INFINITY
    for (const el of all) {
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
    const direction = keyToDirection[event.key]
    if (direction) {
      // Text fields keep their own left/right.
      const typing = (event.target as HTMLElement | null)?.tagName === 'INPUT'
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

  onMounted(() => window.addEventListener('keydown', onKeydown))
  onBeforeUnmount(() => window.removeEventListener('keydown', onKeydown))

  return { move, focusFirst, back }
}
