import { onBeforeUnmount, onMounted, ref } from 'vue'
import type { Direction } from './useSpatialNav'
import { notePadInput } from './padActivity'

/** Standard-mapping indices (https://w3c.github.io/gamepad/#remapping). */
const BUTTON = { a: 0, b: 1, x: 2, y: 3, start: 9, up: 12, down: 13, left: 14, right: 15 } as const
const STICK_THRESHOLD = 0.6
/** A direction the stick already holds lasts until it is back under this: no second press from a trembling thumb. */
const STICK_RELEASE = 0.35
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
    if (pressed(pad, BUTTON.up)) return 'up'
    if (pressed(pad, BUTTON.down)) return 'down'
    if (pressed(pad, BUTTON.left)) return 'left'
    if (pressed(pad, BUTTON.right)) return 'right'
    // The stick: the direction it holds, else the one it leans to most (a push to the right is never "up").
    const [x = 0, y = 0] = pad.axes
    const along = { up: -y, down: y, left: -x, right: x }
    if (held && along[held.direction] > STICK_RELEASE && along[held.direction] >= Math.max(Math.abs(x), Math.abs(y)) * 0.7) {
      return held.direction
    }
    const leaning: Direction = Math.abs(x) > Math.abs(y) ? (x > 0 ? 'right' : 'left') : (y > 0 ? 'down' : 'up')
    return along[leaning] > STICK_THRESHOLD ? leaning : undefined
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
