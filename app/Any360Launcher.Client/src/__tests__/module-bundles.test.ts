import { existsSync, readdirSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { exportNames } from '../../vite.shims'

// NetVue's vue shim, as the installed client package ships it (not in its exports map).
const VUE_SHIM = readFileSync(resolve('node_modules/@GaetanVigner/client/dist/shims.js'), 'utf8')

// Module bundles do not get vue, vue-router, @any360/ui or @any360/launcher
// themselves: the import map points them at shims re-exporting the host's
// instances. A name a bundle imports but a shim lacks fails only at run time
// ("does not provide an export named ..."), so check every built bundle.
const plugins = resolve('app/plugins')
const bundles = readdirSync(plugins)
  .map(name => ({ name, file: resolve(plugins, name, 'client/dist/index.js') }))
  .filter(b => existsSync(b.file))

function imported(source: string, from: string): string[] {
  const names: string[] = []
  const pattern = new RegExp(`import\s*\{([^}]*)\}\s*from\s*["']${from.replace('/', '\/')}["']`, 'g')
  for (const m of source.matchAll(pattern)) {
    for (const part of m[1]!.split(',')) {
      const name = part.trim().split(/\s+as\s+/)[0]!.trim()
      if (name) names.push(name)
    }
  }
  return names
}

const shims: Record<string, Set<string>> = {
  vue: new Set([...VUE_SHIM.matchAll(/export const (\w+) =/g)].map(m => m[1]!)),
  '@any360/ui': new Set(exportNames(resolve('design-system/src/index.ts'))),
  '@any360/launcher': new Set(exportNames(resolve('app/Any360Launcher.Client/src/launcher.ts'))),
}

describe('module bundles', () => {
  it('are built', () => {
    expect(bundles.length).toBeGreaterThan(0)
  })

  it.each(bundles)('$name imports only what the host shims export', ({ file }) => {
    const source = readFileSync(file, 'utf8')
    for (const [from, exported] of Object.entries(shims)) {
      expect(imported(source, from).filter(name => !exported.has(name)), from).toEqual([])
    }
  })
})
