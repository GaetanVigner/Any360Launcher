import { onBeforeUnmount, onMounted, ref } from 'vue'
import { notePadInput } from '@any360/ui'
import { POSITIONS, type Position } from './layout'

/**
 * The pads connected to the launcher, read through the browser Gamepad API (WebView2, WKWebView; WebKitGTK only when
 * built with gamepad support, which is why the page also works with the mouse and keyboard alone).
 *
 * Player n is the n-th connected pad by the browser's index, as Any360 gives a new pad the lowest free player slot
 * (Any360 docs/GLYPHS.md, "Several players").
 */

/** Glyph families, as Any360's glyph sets name them. */
export type Family = 'xbox360' | 'xbox_one' | 'ps3' | 'ps4' | 'ps5' | 'switch' | 'steam_controller' | 'steam_deck'

export const FAMILY_NAMES: Record<Family, string> = {
  xbox360: 'Xbox', xbox_one: 'Xbox One / Series', ps3: 'PlayStation 3', ps4: 'PlayStation 4', ps5: 'PlayStation 5',
  switch: 'Switch', steam_controller: 'Steam Controller', steam_deck: 'Steam Deck',
}

const PRODUCTS: Record<string, Record<string, Family>> = {
  '054c': { '0268': 'ps3', '05c4': 'ps4', '09cc': 'ps4', '0ba0': 'ps4', '0ce6': 'ps5', '0df2': 'ps5' },
  '28de': { '1205': 'steam_deck', '1102': 'steam_controller', '1142': 'steam_controller' },
}
const VENDORS: Record<string, Family> = { '045e': 'xbox_one', '054c': 'ps4', '057e': 'switch', '28de': 'steam_controller' }

/**
 * A pad's family from the browser's id: Chromium writes "<name> (STANDARD GAMEPAD Vendor: 054c Product: 0ce6)",
 * Firefox "054c-0ce6-<name>"; Chromium's XInput pads say "XInput" without a vendor (an Xbox 360 or a newer Xbox pad,
 * or any pad Steam Input presents as one: they look the same, the 360's glyphs fit them all).
 */
export function familyOf(id: string): Family {
  const match = /vendor:\s*([0-9a-f]{4}).*product:\s*([0-9a-f]{4})/i.exec(id) ?? /^([0-9a-f]{4})-([0-9a-f]{4})-/i.exec(id)
  const vendor = match?.[1]?.toLowerCase()
  const product = match?.[2]?.toLowerCase()
  if (vendor) {
    const known = PRODUCTS[vendor]?.[product ?? ''] ?? VENDORS[vendor]
    if (known) {
      return known
    }
  }

  const name = id.toLowerCase()
  if (/dualsense/.test(name)) return 'ps5'
  if (/dualshock|playstation|wireless controller/.test(name)) return 'ps4'
  if (/nintendo|pro controller|joy-con/.test(name)) return 'switch'
  if (/steam deck/.test(name)) return 'steam_deck'
  if (/xbox one|xbox series|xbox wireless/.test(name)) return 'xbox_one'
  return 'xbox360'
}

/** The button that confirms on a pad family: south, except on Nintendo pads, where it is the east one (labelled A). */
export function confirmPosition(family: Family): Position {
  return family === 'switch' ? 'east' : 'south'
}

export function backPosition(family: Family): Position {
  return family === 'switch' ? 'south' : 'east'
}

export interface Pad {
  /** The browser's index for it. */
  index: number
  /** 0 for the first player. */
  player: number
  id: string
  family: Family
}

export type Direction = 'up' | 'down' | 'left' | 'right'

export interface PadHandlers {
  move?: (direction: Direction, pad: Pad) => void
  /** A button went down (by position); `confirm`/`back` say what it means on that pad. */
  press?: (position: Position, pad: Pad, meaning: 'confirm' | 'back' | null) => void
  /** Any input of a pad: buttons, or a stick pushed past half. */
  touched?: (pad: Pad) => void
}

const STICK = 0.6
const TRIGGER = 0.5
const REPEAT_DELAY_MS = 380
const REPEAT_RATE_MS = 120

/** The connected pads, players numbered in the browser's order. */
export function readPads(source: () => (Gamepad | null)[] = () => [...(navigator.getGamepads?.() ?? [])]): { pad: Pad; raw: Gamepad }[] {
  return source()
    .filter((g): g is Gamepad => !!g && g.connected)
    .sort((a, b) => a.index - b.index)
    .map((raw, player) => ({ raw, pad: { index: raw.index, player, id: raw.id, family: familyOf(raw.id) } }))
}

/** Which of the page's buttons a raw pad holds, by position. */
export function heldPositions(raw: Gamepad): Set<Position> {
  const held = new Set<Position>()
  POSITIONS.forEach((position, i) => {
    const button = raw.buttons[i]
    if (button && (button.pressed || button.value > TRIGGER)) {
      held.add(position)
    }
  })
  return held
}

function stickDirection(raw: Gamepad): Direction | undefined {
  const [x = 0, y = 0] = raw.axes
  if (y < -STICK) return 'up'
  if (y > STICK) return 'down'
  if (x < -STICK) return 'left'
  if (x > STICK) return 'right'
  return undefined
}

const DPAD: [Position, Direction][] = [['dpad_up', 'up'], ['dpad_down', 'down'], ['dpad_left', 'left'], ['dpad_right', 'right']]

/**
 * Every connected pad, polled each frame: the D-pad and left stick move (with key-like auto-repeat), a button going
 * down is a press. `navigating` false (a button being chosen) turns moves off: the D-pad is then a button like the
 * others.
 */
export function usePads(handlers: PadHandlers, navigating: () => boolean = () => true,
  source?: () => (Gamepad | null)[]) {
  const pads = ref<Pad[]>([])
  let frame = 0
  const previous = new Map<number, Set<Position>>()
  const held = new Map<number, { direction: Direction; since: number; last: number }>()

  function poll(now: number) {
    const all = readPads(source)
    if (all.length !== pads.value.length || all.some((p, i) => p.pad.id !== pads.value[i]?.id || p.pad.index !== pads.value[i]?.index)) {
      pads.value = all.map(p => p.pad)
    }

    for (const { pad, raw } of all) {
      const down = heldPositions(raw)
      const before = previous.get(pad.index) ?? down
      previous.set(pad.index, down)
      const stick = stickDirection(raw)
      if (down.size || stick) {
        notePadInput(now) // Steam's keyboard mirror of it is dropped meanwhile.
      }
      if ([...down].some(p => !before.has(p)) || stick) {
        handlers.touched?.(pad)
      }

      const direction = navigating() ? (DPAD.find(([p]) => down.has(p))?.[1] ?? stick) : undefined
      const repeat = held.get(pad.index)
      if (!direction) {
        held.delete(pad.index)
      } else if (!repeat || repeat.direction !== direction) {
        held.set(pad.index, { direction, since: now, last: now })
        handlers.move?.(direction, pad)
      } else if (now - repeat.since > REPEAT_DELAY_MS && now - repeat.last > REPEAT_RATE_MS) {
        repeat.last = now
        handlers.move?.(direction, pad)
      }

      for (const position of down) {
        if (!before.has(position) && !(navigating() && DPAD.some(([p]) => p === position))) {
          const meaning = position === confirmPosition(pad.family) ? 'confirm' : position === backPosition(pad.family) ? 'back' : null
          handlers.press?.(position, pad, meaning)
        }
      }
    }

    frame = requestAnimationFrame(poll)
  }

  onMounted(() => (frame = requestAnimationFrame(poll)))
  onBeforeUnmount(() => cancelAnimationFrame(frame))

  /** Whether a pad still holds any button (a choice waits for its pad's buttons to be released). */
  function holding(index: number): boolean {
    return (previous.get(index)?.size ?? 0) > 0
  }

  return { pads, holding, poll }
}
