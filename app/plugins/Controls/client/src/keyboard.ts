/**
 * The keyboard and mouse player: one layout (there is one keyboard), the player it plays, and mouse look.
 *
 * Stored in the same "inputBindings" document as the pads, profile "keyboard_mouse" (Any360 docs/GLYPHS.md section 2):
 * buttons as `"xbox:a": ["key:space"]`, each stick axis from two keys (`"xbox:left_y": ["key:w", {"control": "key:s",
 * "value": -1}]`) and, for mouse look, `mouse:x` / `mouse:y` with a sensitivity on the right stick. Any360 hands it to
 * the runtime's keyboard driver (any360/host/keyboard_binds.h); the player is the option "keyboardPlayer"
 * (--any360_keyboard_player: 1 to 4, 0 none).
 */
import { tr } from './i18n'
import { TARGETS, type Target } from './targets'

/** A key or mouse button, as the bindings file names it (`key:space`, `mouse:left`). */
export type KeySource = string

/** The keyboard page's controls: the pad's sixteen and each stick's four directions. */
export const KEY_TARGETS = [
  ...TARGETS.filter(t => t.side === 'left').map(t => ({ id: t.id as KeyTarget, get label() { return t.label }, side: 'left' as const, anchor: t.id as Target, glyph: t.own as string })),
  { id: 'lstick_up', get label() { return tr('controls.targets.lstick_up') }, side: 'left', anchor: 'ls', glyph: 'left_y+' },
  { id: 'lstick_down', get label() { return tr('controls.targets.lstick_down') }, side: 'left', anchor: 'ls', glyph: 'left_y-' },
  { id: 'lstick_left', get label() { return tr('controls.targets.lstick_left') }, side: 'left', anchor: 'ls', glyph: 'left_x-' },
  { id: 'lstick_right', get label() { return tr('controls.targets.lstick_right') }, side: 'left', anchor: 'ls', glyph: 'left_x+' },
  ...TARGETS.filter(t => t.side === 'right').map(t => ({ id: t.id as KeyTarget, get label() { return t.label }, side: 'right' as const, anchor: t.id as Target, glyph: t.own as string })),
  { id: 'rstick_up', get label() { return tr('controls.targets.rstick_up') }, side: 'right', anchor: 'rs', glyph: 'right_y+' },
  { id: 'rstick_down', get label() { return tr('controls.targets.rstick_down') }, side: 'right', anchor: 'rs', glyph: 'right_y-' },
  { id: 'rstick_left', get label() { return tr('controls.targets.rstick_left') }, side: 'right', anchor: 'rs', glyph: 'right_x-' },
  { id: 'rstick_right', get label() { return tr('controls.targets.rstick_right') }, side: 'right', anchor: 'rs', glyph: 'right_x+' },
] as const satisfies readonly { id: string; label: string; side: 'left' | 'right'; anchor: Target; glyph: string }[]

type StickTarget = 'lstick_up' | 'lstick_down' | 'lstick_left' | 'lstick_right' | 'rstick_up' | 'rstick_down' | 'rstick_left' | 'rstick_right'
export type KeyTarget = Target | StickTarget

export type KeyLayout = Record<KeyTarget, KeySource>

export interface Keyboard {
  layout: KeyLayout
  /** Mouse motion moves the right stick. */
  mouseLook: boolean
  sensitivity: number
}

/** A PC game's usual layout: WASD and the mouse, triggers on the mouse buttons. */
export function defaultKeyboard(): Keyboard {
  return {
    layout: {
      lt: 'mouse:right', rt: 'mouse:left', lb: 'key:q', rb: 'key:e', back: 'key:tab', start: 'key:enter',
      a: 'key:space', b: 'key:c', x: 'key:r', y: 'key:f', ls: 'key:shift', rs: 'key:v',
      up: 'key:1', down: 'key:2', left: 'key:3', right: 'key:4',
      lstick_up: 'key:w', lstick_down: 'key:s', lstick_left: 'key:a', lstick_right: 'key:d',
      rstick_up: 'key:up', rstick_down: 'key:down', rstick_left: 'key:left', rstick_right: 'key:right',
    },
    mouseLook: true,
    sensitivity: 1,
  }
}

/** Keys and mouse buttons bound twice: shown in red, and the layout cannot be saved. */
export function keyDuplicates(layout: KeyLayout): Set<KeyTarget> {
  const by = new Map<KeySource, KeyTarget[]>()
  for (const t of KEY_TARGETS) by.set(layout[t.id], [...(by.get(layout[t.id]) ?? []), t.id])
  return new Set([...by.values()].filter(list => list.length > 1).flat())
}

const AXES = [
  { axis: 'left_x', plus: 'lstick_right', minus: 'lstick_left' },
  { axis: 'left_y', plus: 'lstick_up', minus: 'lstick_down' },
  { axis: 'right_x', plus: 'rstick_right', minus: 'rstick_left' },
  { axis: 'right_y', plus: 'rstick_up', minus: 'rstick_down' },
] as const

type Source = string | { control: string; value?: number; invert?: boolean; sensitivity?: number }
const control = (s: Source) => (typeof s === 'string' ? s : s.control)
const sign = (s: Source) => (typeof s === 'string' ? 1 : Math.sign((s.value ?? 1) * (s.invert ? -1 : 1)) || 1)
const isKey = (s: string) => s.startsWith('key:') || s.startsWith('mouse:') && !['mouse:x', 'mouse:y'].includes(s)

/** The keyboard profile of a bindings document (none: the default layout). */
export function readKeyboard(profile: Record<string, unknown> | undefined): Keyboard {
  const keyboard = defaultKeyboard()
  if (!profile) return keyboard
  for (const t of TARGETS) {
    const sources = profile[`xbox:${t.id}`]
    if (Array.isArray(sources) && typeof sources[0] === 'string' && isKey(sources[0])) keyboard.layout[t.id] = sources[0]
  }

  let mouse = false
  for (const { axis, plus, minus } of AXES) {
    const sources = profile[`xbox:${axis}`]
    if (!Array.isArray(sources)) continue
    for (const s of sources as Source[]) {
      const name = control(s)
      if (name === 'mouse:x' || name === 'mouse:y') {
        mouse = true
        if (typeof s === 'object' && s.sensitivity) keyboard.sensitivity = s.sensitivity
      } else if (isKey(name)) {
        keyboard.layout[sign(s) > 0 ? plus : minus] = name
      }
    }
  }

  if (AXES.some(a => Array.isArray(profile[`xbox:${a.axis}`]))) keyboard.mouseLook = mouse
  return keyboard
}

/** The keyboard profile for `keyboard`: every control written (so no runtime default shares a key with it). */
export function writeKeyboard(keyboard: Keyboard): Record<string, unknown> {
  const profile: Record<string, unknown> = {}
  for (const t of TARGETS) profile[`xbox:${t.id}`] = [keyboard.layout[t.id]]
  for (const { axis, plus, minus } of AXES) {
    const sources: Source[] = [keyboard.layout[plus], { control: keyboard.layout[minus], value: -1 }]
    if (keyboard.mouseLook && axis.startsWith('right')) {
      sources.push({ control: axis === 'right_x' ? 'mouse:x' : 'mouse:y', sensitivity: keyboard.sensitivity })
    }
    profile[`xbox:${axis}`] = sources
  }

  return profile
}

/** A key event's name in the bindings file (`event.code`, so the key is the same on AZERTY and QWERTY), or null. */
export function keyName(event: Pick<KeyboardEvent, 'code'>): KeySource | null {
  const code = event.code
  let m = /^Key([A-Z])$/.exec(code)
  if (m) return `key:${m[1]!.toLowerCase()}`
  m = /^Digit([0-9])$/.exec(code)
  if (m) return `key:${m[1]}`
  m = /^F([1-9]|1[0-2])$/.exec(code)
  if (m) return `key:f${m[1]}`
  m = /^Numpad([0-9])$/.exec(code)
  if (m) return `key:numpad_${m[1]}`
  const named: Record<string, string> = {
    Backquote: 'backtick', Minus: 'minus', Equal: 'equals', Comma: 'comma', Period: 'period', Semicolon: 'semicolon',
    Slash: 'slash', Backslash: 'backslash', BracketLeft: 'left_bracket', BracketRight: 'right_bracket', Quote: 'quote',
    Enter: 'enter', Space: 'space', Tab: 'tab', Backspace: 'backspace', Delete: 'delete', Insert: 'insert',
    Home: 'home', End: 'end', PageUp: 'page_up', PageDown: 'page_down', ArrowLeft: 'left', ArrowRight: 'right',
    ArrowUp: 'up', ArrowDown: 'down', ShiftLeft: 'shift', ShiftRight: 'shift', ControlLeft: 'control',
    ControlRight: 'control', AltLeft: 'alt', AltRight: 'alt', CapsLock: 'caps_lock', NumpadEnter: 'numpad_enter',
    NumpadAdd: 'numpad_plus', NumpadSubtract: 'numpad_minus', NumpadMultiply: 'numpad_multiply',
    NumpadDivide: 'numpad_divide', PrintScreen: 'print_screen', Pause: 'pause', NumLock: 'num_lock',
    ScrollLock: 'scroll_lock',
  }
  return named[code] ? `key:${named[code]}` : null
}

/** A mouse button's name (0 left, 1 middle, 2 right; the runtime reads only these three). */
export function mouseName(button: number): KeySource | null {
  return ({ 0: 'mouse:left', 1: 'mouse:middle', 2: 'mouse:right' } as Record<number, string>)[button] ?? null
}

/** A key's name for screen readers and when its image is missing. */
export function sourceLabel(source: KeySource): string {
  const [kind, name = ''] = source.split(':')
  if (kind === 'mouse') return ['left', 'right', 'middle'].includes(name) ? tr(`controls.mouse.${name}`) : name
  return name.length === 1 ? name.toUpperCase() : name.replace(/_/g, ' ')
}
