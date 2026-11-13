import { readFileSync, existsSync } from 'node:fs'
import { dirname, resolve } from 'node:path'
import type { Plugin } from 'vite'

/**
 * Shims that let module bundles share the core app's instances of
 * '@any360/ui' and '@any360/launcher' — the same technique NetVue uses for
 * vue/vue-router. The app puts each module on window (extraGlobals in
 * main.ts); the import map maps the package name to /shims/<name>.js, which
 * re-exports every name from that global. Module bundles mark both packages
 * external, so there is one copy of each in the page.
 *
 * The export list is read from the package's own source, so it never drifts:
 * `export function|const X`, `export { default as X }`, `export { a, b as c }`
 * (types skipped), and `export * from './x'` followed into that file.
 */
export function exportNames(file: string, seen = new Set<string>()): string[] {
  if (seen.has(file) || !existsSync(file)) {
    return []
  }

  seen.add(file)
  const source = readFileSync(file, 'utf8')
  const names = new Set<string>()

  for (const m of source.matchAll(/^export\s+(?:async\s+)?(?:function|const|let|class)\s+([A-Za-z_$][\w$]*)/gm)) {
    names.add(m[1]!)
  }

  for (const m of source.matchAll(/^export\s*\{([^}]*)\}/gm)) {
    for (const part of m[1]!.split(',')) {
      const item = part.trim()
      if (!item || item.startsWith('type ')) continue
      const alias = item.split(/\s+as\s+/).pop()!.trim()
      names.add(alias)
    }
  }

  for (const m of source.matchAll(/^export\s+\*\s+from\s+['"](.+)['"]/gm)) {
    const target = resolve(dirname(file), m[1]!)
    for (const name of exportNames(target.endsWith('.ts') ? target : `${target}.ts`, seen)) {
      names.add(name)
    }
  }

  return [...names].sort()
}

export function shimSource(globalName: string, entry: string): string {
  const lines = [`const ns = window.${globalName}`]
  for (const name of exportNames(entry)) {
    lines.push(`export const ${name} = ns.${name}`)
  }
  return lines.join('\n') + '\n'
}

export function any360Shims(shims: Record<string, { global: string; entry: string }>): Plugin {
  const files = new Map(Object.entries(shims).map(([file, s]) => [`/shims/${file}`, s]))

  return {
    name: 'any360-shims',
    configureServer(server) {
      server.middlewares.use((req, res, next) => {
        const shim = req.url ? files.get(req.url) : undefined
        if (!shim) return next()
        res.setHeader('Content-Type', 'application/javascript')
        res.end(shimSource(shim.global, shim.entry))
      })
    },
    generateBundle() {
      for (const [path, shim] of files) {
        this.emitFile({ type: 'asset', fileName: path.slice(1), source: shimSource(shim.global, shim.entry) })
      }
    },
  }
}
