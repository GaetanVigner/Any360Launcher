import type { KeyBinding } from '@any360/ui'

// Defaults until Any360 publishes its controls schema (roadmap phase 3).
export const bindings: KeyBinding[] = [
  { action: 'Sauter', gamepad: 'A', keyboard: ['Espace'] },
  { action: 'Tirer', gamepad: 'RT', keyboard: ['Clic G'] },
  { action: 'Viser', gamepad: 'LT', keyboard: ['Clic D'] },
  { action: 'Interagir', gamepad: 'X', keyboard: ['E'] },
  { action: 'Carte', gamepad: 'Back', keyboard: ['M'] },
  { action: 'Pause', gamepad: 'Start', keyboard: ['Échap'] },
]
