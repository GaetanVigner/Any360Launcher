import { onBeforeUnmount, onMounted, ref } from 'vue'
import type { Direction } from './useSpatialNav'
import { notePadInput } from './padActivity'

/** Standard-mapping indices (https://w3c.github.io/gamepad/#remapping). */
const BUTTON = { a: 0, b: 1, x: 2, y: 3, start: 9, up: 12, down: 13, left: 14, right: 15 } as const
const STICK_THRESHOLD = 0.6
const REPEAT_DELAY_MS = 380
const REPEAT_RATE_MS = 120

export interface GamepadHandlers {
  move: (direction: Direction) => void
  /** A — defaults to clicking the focused element. */
  confirm?: () => void
  back?: () => void
  /** X — a secondary action (Big Picture: the focused game's settings). */
  secondary?: () => void
  search?: () => void
  menu?: () => void
}

/**
 * Reads the first connected controller through the browser Gamepad API and
 * turns it into UI actions: D-pad and left stick move focus (with key-like
 * auto-repeat), A confirms, B goes back, X is a secondary action, Y searches, Start opens the menu.
 *
 * WebView2 (Windows) and WKWebView expose the Gamepad API; WebKitGTK (Steam
 * Deck) does not reliably, which is why the roadmap moves controller input
 * into the native shell later — it will call the same handlers.
 */
export function useGamepad(handlers: GamepadHandlers) {
  const connected = ref(false)
  let frame = 0
  // Null until the first read: buttons already held when the screen opens (the B that left the previous screen)
  // are not presses here.
  let previous: boolean[] | null = null
  let held: { direction: Direction; since: number; last: number } | undefined

  function pressed(pad: Gamepad, index: number) {
    return pad.buttons[index]?.pressed ?? false
  }

  function edge(pad: Gamepad, index: number) {
    return pressed(pad, index) && previous !== null && !previous[index]
  }

  function directionOf(pad: Gamepad): Direction | undefined {
    const [x = 0, y = 0] = pad.axes
    if (pressed(pad, BUTTON.up) || y < -STICK_THRESHOLD) return 'up'
    if (pressed(pad, BUTTON.down) || y > STICK_THRESHOLD) return 'down'
    if (pressed(pad, BUTTON.left) || x < -STICK_THRESHOLD) return 'left'
    if (pressed(pad, BUTTON.right) || x > STICK_THRESHOLD) return 'right'
    return undefined
  }

  function poll(now: number) {
    const pad = navigator.getGamepads?.().find(p => p?.connected) ?? null
    connected.value = pad !== null
    if (pad && previous === null) {
      previous = pad.buttons.map(b => b.pressed)
    } else if (pad) {
      // In use: Steam's keyboard mirror of this input is dropped meanwhile (padActivity).
      if (pad.buttons.some(b => b.pressed) || pad.axes.some(a => Math.abs(a) > 0.3)) {
        notePadInput(now)
      }
      const direction = directionOf(pad)
      if (!direction) {
        held = undefined
      } else if (!held || held.direction !== direction) {
        held = { direction, since: now, last: now }
        handlers.move(direction)
      } else if (now - held.since > REPEAT_DELAY_MS && now - held.last > REPEAT_RATE_MS) {
        held.last = now
        handlers.move(direction)
      }

      if (edge(pad, BUTTON.a)) (handlers.confirm ?? (() => (document.activeElement as HTMLElement | null)?.click()))()
      if (edge(pad, BUTTON.b)) handlers.back?.()
      if (edge(pad, BUTTON.x)) handlers.secondary?.()
      if (edge(pad, BUTTON.y)) handlers.search?.()
      if (edge(pad, BUTTON.start)) handlers.menu?.()
      previous = pad.buttons.map(b => b.pressed)
    }

    frame = requestAnimationFrame(poll)
  }

  onMounted(() => (frame = requestAnimationFrame(poll)))
  onBeforeUnmount(() => cancelAnimationFrame(frame))

  return { connected }
}
