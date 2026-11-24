import index from './glyphs/families.json'
import type { Position } from './layout'
import type { Family } from './pads'

/**
 * Button images: Any360's glyph sets (the same art the game's prompts use), copied by tools/sync-glyphs.mjs. Inlined
 * as data URLs (each SVG is an <img>: their ids never collide in the page).
 */
const sources = import.meta.glob<string>('./glyphs/svg/**/*.svg', { query: '?raw', import: 'default', eager: true })
const families = index.families as Record<Family, Partial<Record<Position | 'guide', string>>>

const urls = new Map<string, string>()

/** The image of a pad family's button, or null when that family's set has none. */
export function glyphUrl(family: Family, control: Position | 'guide'): string | null {
  const file = families[family]?.[control]
  const svg = file ? sources[`./glyphs/svg/${file}`] : undefined
  if (!file || !svg) {
    return null
  }

  let url = urls.get(file)
  if (!url) {
    url = `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`
    urls.set(file, url)
  }

  return url
}

/** A button's name for screen readers and when an image is missing. */
export const POSITION_NAMES: Record<Position, string> = {
  south: 'bouton du bas', east: 'bouton de droite', west: 'bouton de gauche', north: 'bouton du haut',
  left_shoulder: 'bouton gauche (LB)', right_shoulder: 'bouton droit (RB)', left_trigger: 'gâchette gauche',
  right_trigger: 'gâchette droite', left_stick: 'clic du stick gauche', right_stick: 'clic du stick droit',
  dpad_up: 'croix haut', dpad_down: 'croix bas', dpad_left: 'croix gauche', dpad_right: 'croix droite',
  start: 'Start', back: 'Back',
}
