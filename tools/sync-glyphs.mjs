#!/usr/bin/env node
// Copies Any360's pad glyphs (assets/glyphs, built by Any360's tools/make_glyphs.py) into the Controls module, so the
// launcher draws the same button images as the game (docs/GLYPHS.md section 3 in Any360): the pad families' controls
// the remap page shows and the whole keyboard and mouse set; the SVG sources, not the atlases (the page scales them).
//
//   node tools/sync-glyphs.mjs <Any360 checkout>
import { copyFileSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

export const FAMILIES = ['xbox360', 'xbox_one', 'ps3', 'ps4', 'ps5', 'switch', 'steam_controller', 'steam_deck']
export const CONTROLS = [
  'south', 'east', 'west', 'north', 'left_shoulder', 'right_shoulder', 'left_trigger', 'right_trigger',
  'left_stick', 'right_stick', 'dpad_up', 'dpad_down', 'dpad_left', 'dpad_right', 'start', 'back', 'guide',
  'left_x+', 'left_x-', 'left_y+', 'left_y-', 'right_x+', 'right_x-', 'right_y+', 'right_y-',
]

const any360 = process.argv[2]
if (!any360) {
  console.error('usage: node tools/sync-glyphs.mjs <Any360 checkout>')
  process.exit(2)
}

const source = join(any360, 'assets', 'glyphs')
const target = join(dirname(fileURLToPath(import.meta.url)), '..', 'app', 'plugins', 'Controls', 'client', 'src', 'glyphs')
rmSync(target, { recursive: true, force: true })
const index = {}
const files = new Set()
for (const family of FAMILIES) {
  const set = JSON.parse(readFileSync(join(source, `${family}.json`), 'utf8'))
  index[family] = {}
  for (const control of CONTROLS) {
    const svg = set.controls[control]?.svg
    if (svg) {
      index[family][control] = svg
      files.add(svg)
    }
  }
}

// The keyboard and mouse set: every key and mouse control the remap page can bind (the bindings file's names).
const keyboard = JSON.parse(readFileSync(join(source, 'keyboard_mouse.json'), 'utf8'))
index.keyboard_mouse = {}
for (const [control, entry] of Object.entries(keyboard.controls)) {
  index.keyboard_mouse[control] = entry.svg
  files.add(entry.svg)
}

for (const svg of files) {
  mkdirSync(dirname(join(target, 'svg', svg)), { recursive: true })
  copyFileSync(join(source, 'svg', svg), join(target, 'svg', svg))
}

writeFileSync(join(target, 'families.json'), JSON.stringify({ source: 'Any360 assets/glyphs (tools/sync-glyphs.mjs)', families: index }, null, 1) + '\n')
console.log(`${FAMILIES.length} families, ${files.size} SVG files -> ${target}`)
