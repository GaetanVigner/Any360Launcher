/** The Xbox 360 controller's controls the remap page edits, and a pad's buttons by position. */
import { tr } from './i18n'

/** The title's controls this page remaps (`xbox:<id>` in the file), in the diagram's two columns. */
export const TARGETS = [
  { id: 'lt', get label() { return tr('controls.targets.lt') }, short: 'LT', side: 'left', own: 'left_trigger' },
  { id: 'lb', get label() { return tr('controls.targets.lb') }, short: 'LB', side: 'left', own: 'left_shoulder' },
  { id: 'back', get label() { return tr('controls.targets.back') }, short: 'Back', side: 'left', own: 'back' },
  { id: 'ls', get label() { return tr('controls.targets.ls') }, short: 'LS', side: 'left', own: 'left_stick' },
  { id: 'up', get label() { return tr('controls.targets.up') }, short: '↑', side: 'left', own: 'dpad_up' },
  { id: 'left', get label() { return tr('controls.targets.left') }, short: '←', side: 'left', own: 'dpad_left' },
  { id: 'right', get label() { return tr('controls.targets.right') }, short: '→', side: 'left', own: 'dpad_right' },
  { id: 'down', get label() { return tr('controls.targets.down') }, short: '↓', side: 'left', own: 'dpad_down' },
  { id: 'rt', get label() { return tr('controls.targets.rt') }, short: 'RT', side: 'right', own: 'right_trigger' },
  { id: 'rb', get label() { return tr('controls.targets.rb') }, short: 'RB', side: 'right', own: 'right_shoulder' },
  { id: 'start', get label() { return tr('controls.targets.start') }, short: 'Start', side: 'right', own: 'start' },
  { id: 'y', get label() { return tr('controls.targets.y') }, short: 'Y', side: 'right', own: 'north' },
  { id: 'x', get label() { return tr('controls.targets.x') }, short: 'X', side: 'right', own: 'west' },
  { id: 'b', get label() { return tr('controls.targets.b') }, short: 'B', side: 'right', own: 'east' },
  { id: 'a', get label() { return tr('controls.targets.a') }, short: 'A', side: 'right', own: 'south' },
  { id: 'rs', get label() { return tr('controls.targets.rs') }, short: 'RS', side: 'right', own: 'right_stick' },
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
