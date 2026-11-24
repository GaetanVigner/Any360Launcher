/** The Xbox 360 controller's controls the remap page edits, and a pad's buttons by position. */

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
