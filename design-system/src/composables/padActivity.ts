/**
 * Steam Input (Steam Deck, or Steam running on a desktop) often mirrors a
 * controller as keyboard keys — D-pad as arrows, A as Enter, B as Escape,
 * with the keyboard's own auto-repeat — while the page also reads the same
 * controller through the Gamepad API. Each press would then act twice: two
 * rows per press, several more while held, A toggling a setting back, B
 * closing a window and then leaving the screen.
 *
 * useGamepad notes here when the controller is in use; the keyboard handlers
 * of the TV screens drop navigation keys that arrive meanwhile
 * (isMirroredPadKey). A keyboard used on its own, or with a controller left
 * untouched for a moment, works as before.
 */

/** How long after the controller's last input a navigation key is taken for Steam's mirror of it. */
export const PAD_QUIET_MS = 1500

const NAV_KEYS = new Set(['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Enter', ' ', 'Escape', 'Backspace'])

let lastPadInput = Number.NEGATIVE_INFINITY

/** The controller is in use (a button held, a stick or trigger pushed) at `now` (performance.now()). */
export function notePadInput(now = performance.now()) {
  lastPadInput = now
}

export function padRecentlyUsed(now = performance.now()) {
  return now - lastPadInput < PAD_QUIET_MS
}

/** A navigation key arriving while the controller is in use: Steam's mirror of a press already handled. */
export function isMirroredPadKey(event: KeyboardEvent, now = performance.now()) {
  return NAV_KEYS.has(event.key) && padRecentlyUsed(now)
}

/** Tests: forget the controller. */
export function resetPadActivity() {
  lastPadInput = Number.NEGATIVE_INFINITY
}
