import { mkdtempSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { exportNames, shimSource } from '../../vite.shims'

function pkg(files: Record<string, string>): string {
  const dir = mkdtempSync(join(tmpdir(), 'shims-'))
  for (const [name, source] of Object.entries(files)) {
    writeFileSync(join(dir, name), source)
  }
  return join(dir, 'index.ts')
}

describe('exportNames', () => {
  it('reads functions, consts, classes, re-exports with aliases, and follows export *', () => {
    const entry = pkg({
      'index.ts': [
        'export function a() {}',
        'export async function b() {}',
        'export const c = 1',
        'export class D {}',
        "export { default as E } from './e.vue'",
        "export { f, g as G, type T } from './x'",
        'export type U = string',
        'export interface V {}',
        "export * from './more'",
      ].join('\n'),
      'more.ts': "export const fromMore = 1\nexport * from './index'\n",
    })
    expect(exportNames(entry)).toEqual(['D', 'E', 'G', 'a', 'b', 'c', 'f', 'fromMore'])
  })

  it('is empty for a missing file', () => {
    expect(exportNames(join(tmpdir(), 'nope-' + Date.now() + '.ts'))).toEqual([])
  })

  it('covers the real launcher API', () => {
    const names = exportNames(resolve('app/Any360Launcher.Client/src/launcher.ts'))
    for (const name of ['games', 'status', 'sections', 'launch', 'refresh', 'getOptions', 'setOption', 'registerSection', 'openOptions', 'notify']) {
      expect(names).toContain(name)
    }
  })
})

describe('shimSource', () => {
  it('re-exports every name from the window global', () => {
    const entry = pkg({ 'index.ts': 'export const x = 1\nexport function y() {}\n' })
    expect(shimSource('Any360UI', entry)).toBe('const ns = window.Any360UI\nexport const x = ns.x\nexport const y = ns.y\n')
  })
})
