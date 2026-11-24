import { tr } from './i18n'

/**
 * Each player's number and colour, the same everywhere on the page (tabs, cards, the selected entry, the line): the
 * order console pads light their player number in, and the PlayStation lightbar's colours for players 1 to 4.
 */
export const PLAYER_COLORS = ['#3b82f6', '#ef4444', '#22c55e', '#ec4899'] as const
export const PLAYER_COLOR_NAMES = new Proxy([] as string[], {
  get: (target, index) => (typeof index === 'string' && /^[0-3]$/.test(index) ? tr(`controls.colors.${index}`) : Reflect.get(target, index)),
})
/** The keyboard's accent when it plays no player. */
export const KEYBOARD_COLOR = '#94a3b8'
/** The shared layout's accent (no player). */
export const SHARED_COLOR = '#a78bfa'

export function playerColor(player: number | null): string {
  return player === null ? SHARED_COLOR : PLAYER_COLORS[player % PLAYER_COLORS.length]!
}

/** A short rumble on the browser's pad `index` so its player knows which pad is which (pads without motors ignore it). */
export function rumble(index: number, source: () => (Gamepad | null)[] = () => [...(navigator.getGamepads?.() ?? [])]) {
  const actuator = source().find(g => g?.index === index)?.vibrationActuator as
    | { playEffect?: (type: string, params: object) => Promise<unknown> } | null | undefined
  actuator?.playEffect?.('dual-rumble', { duration: 220, strongMagnitude: 0.5, weakMagnitude: 0.8 })?.catch(() => {})
}
