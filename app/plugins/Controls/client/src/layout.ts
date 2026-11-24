/**
 * Button layouts: which physical button of a pad does each control of the Xbox 360 controller the title reads.
 *
 * The option "inputBindings" holds Any360's bindings file (Any360 docs/GLYPHS.md section 2), as the launcher passes it
 * with --any360_input_bindings: profile "gamepad" is the layout every player shares, "player<n>" (base "gamepad") a
 * split-screen player's own. A pad's buttons are named by position (south is where the Xbox A is on every pad), so one
 * layout serves every pad family. Entries this page does not edit (sticks, keyboard and mouse, other profiles) are kept
 * as they are.
 */

/** The title's controls this page remaps (`xbox:<id>` in the file), in the diagram's two columns. */
export const TARGETS = [
  { id: 'lt', label: 'Gâchette G', short: 'LT', side: 'left', own: 'left_trigger' },
  { id: 'lb', label: 'Bouton G', short: 'LB', side: 'left', own: 'left_shoulder' },
  { id: 'back', label: 'Back', short: 'Back', side: 'left', own: 'back' },
  { id: 'ls', label: 'Clic stick G', short: 'LS', side: 'left', own: 'left_stick' },
  { id: 'up', label: 'Croix haut', short: '↑', side: 'left', own: 'dpad_up' },
  { id: 'left', label: 'Croix gauche', short: '←', side: 'left', own: 'dpad_left' },
  { id: 'right', label: 'Croix droite', short: '→', side: 'left', own: 'dpad_right' },
  { id: 'down', label: 'Croix bas', short: '↓', side: 'left', own: 'dpad_down' },
  { id: 'rt', label: 'Gâchette D', short: 'RT', side: 'right', own: 'right_trigger' },
  { id: 'rb', label: 'Bouton D', short: 'RB', side: 'right', own: 'right_shoulder' },
  { id: 'start', label: 'Start', short: 'Start', side: 'right', own: 'start' },
  { id: 'y', label: 'Y', short: 'Y', side: 'right', own: 'north' },
  { id: 'x', label: 'X', short: 'X', side: 'right', own: 'west' },
  { id: 'b', label: 'B', short: 'B', side: 'right', own: 'east' },
  { id: 'a', label: 'A', short: 'A', side: 'right', own: 'south' },
  { id: 'rs', label: 'Clic stick D', short: 'RS', side: 'right', own: 'right_stick' },
] as const

export type Target = (typeof TARGETS)[number]['id']
export type Position = (typeof TARGETS)[number]['own']

/**
 * A pad's buttons by position, in the order of the browser's standard gamepad mapping
 * (https://w3c.github.io/gamepad/#remapping): button i of a standard pad is POSITIONS[i].
 */
export const POSITIONS: readonly Position[] = [
  'south', 'east', 'west', 'north', 'left_shoulder', 'right_shoulder', 'left_trigger', 'right_trigger',
  'back', 'start', 'left_stick', 'right_stick', 'dpad_up', 'dpad_down', 'dpad_left', 'dpad_right',
]

export type Layout = Record<Target, Position>

export const PLAYERS = 4

/** The layout as the controller is built: every control on its own button. */
export function identity(): Layout {
  return Object.fromEntries(TARGETS.map(t => [t.id, t.own])) as Layout
}

export function sameLayout(a: Layout, b: Layout): boolean {
  return TARGETS.every(t => a[t.id] === b[t.id])
}

/** The controls sharing a button with another one: the entries shown in red, and why a layout cannot be saved. */
export function duplicates(layout: Layout): Set<Target> {
  const by = new Map<Position, Target[]>()
  for (const t of TARGETS) {
    by.set(layout[t.id], [...(by.get(layout[t.id]) ?? []), t.id])
  }

  return new Set([...by.values()].filter(list => list.length > 1).flat())
}

/** What the page edits: the shared layout and each player's own (null: the player uses the shared one). */
export interface Layouts {
  shared: Layout
  players: (Layout | null)[]
}

type Profile = Record<string, unknown>
interface BindingsFile {
  version: number
  profiles: Record<string, Profile>
  [key: string]: unknown
}

const isPosition = (value: unknown): value is Position => POSITIONS.includes(value as Position)

/** A profile's layout over `base`: a target it names with exactly one pad button replaces the base's. */
function readProfile(profile: Profile | undefined, base: Layout): Layout {
  const layout = { ...base }
  for (const t of TARGETS) {
    const sources = profile?.[`xbox:${t.id}`]
    if (Array.isArray(sources) && sources.length === 1 && isPosition(sources[0])) {
      layout[t.id] = sources[0]
    }
  }

  return layout
}

function parseFile(json: string | null | undefined): BindingsFile | null {
  if (!json) {
    return null
  }

  try {
    const file = JSON.parse(json) as BindingsFile
    return file && file.version === 1 && typeof file.profiles === 'object' && file.profiles ? file : null
  } catch {
    return null
  }
}

/** The layouts of an "inputBindings" value (empty or unreadable: every control on its own button). */
export function readLayouts(json: string | null | undefined): Layouts {
  const file = parseFile(json)
  const shared = readProfile(file?.profiles.gamepad, identity())
  const players = Array.from({ length: PLAYERS }, (_, i) => {
    const own = file?.profiles[`player${i + 1}`]
    return own ? readProfile(own, shared) : null
  })
  return { shared, players }
}

/** `profile` with the targets this page edits written where they differ from `base` (and the others kept). */
function writeProfile(profile: Profile | undefined, layout: Layout, base: Layout): Profile {
  const next: Profile = Object.fromEntries(Object.entries(profile ?? {}).filter(([key]) => !TARGETS.some(t => key === `xbox:${t.id}`)))
  for (const t of TARGETS) {
    if (layout[t.id] !== base[t.id]) {
      next[`xbox:${t.id}`] = [layout[t.id]]
    }
  }

  return next
}

/**
 * The "inputBindings" value for `layouts`, on top of `previous` (its other entries kept): null when nothing is left
 * to pass (every control on its own button, no other entry), so the game is launched as it is.
 */
export function writeLayouts(layouts: Layouts, previous?: string | null): string | null {
  const file: BindingsFile = parseFile(previous) ?? { version: 1, profiles: {} }
  const profiles: Record<string, Profile> = { ...file.profiles }
  profiles.gamepad = writeProfile(profiles.gamepad, layouts.shared, identity())
  layouts.players.forEach((own, i) => {
    const name = `player${i + 1}`
    if (own && !sameLayout(own, layouts.shared)) {
      profiles[name] = { ...writeProfile(profiles[name], own, layouts.shared), base: 'gamepad' }
    } else {
      delete profiles[name]
    }
  })

  for (const [name, profile] of Object.entries(profiles)) {
    if (Object.keys(profile).length === 0) {
      delete profiles[name]
    }
  }

  return Object.keys(profiles).length === 0 ? null : JSON.stringify({ ...file, version: 1, profiles })
}

/** The layout a tab shows: the shared one, or player n's (their own, else the shared one). */
export function layoutOf(layouts: Layouts, player: number | null): Layout {
  return player === null ? layouts.shared : layouts.players[player] ?? layouts.shared
}

/** Every layout's duplicates checked: what "Valider" needs. */
export function valid(layouts: Layouts): boolean {
  return duplicates(layouts.shared).size === 0 && layouts.players.every(p => !p || duplicates(p).size === 0)
}
