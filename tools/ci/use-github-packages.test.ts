import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { apply, npmrc, nugetConfig, unpinNetVueTarballs } from './use-github-packages.mjs'

const lock = {
  name: 'any360launcher',
  lockfileVersion: 3,
  packages: {
    '': { name: 'any360launcher' },
    'node_modules/@GaetanVigner/client': {
      version: '0.3.1',
      resolved: 'http://127.0.0.1:4873/@GaetanVigner/client/-/client-0.3.1.tgz',
      integrity: 'sha512-local',
    },
    'app/plugins/Library/client/node_modules/@GaetanVigner/plugin-sdk': {
      version: '0.3.0',
      resolved: 'http://127.0.0.1:4873/@GaetanVigner/plugin-sdk/-/plugin-sdk-0.3.0.tgz',
      integrity: 'sha512-local2',
    },
    'node_modules/vue': { version: '3.5.45', resolved: 'https://registry.npmjs.org/vue/-/vue-3.5.45.tgz', integrity: 'sha512-vue' },
  },
}

describe('use-github-packages', () => {
  it('unpins only the NetVue tarballs, keeping their versions', () => {
    const { lock: out, changed } = unpinNetVueTarballs(lock)
    expect(changed).toBe(2)
    expect(out.packages['node_modules/@GaetanVigner/client']).toEqual({ version: '0.3.1' })
    expect(out.packages['app/plugins/Library/client/node_modules/@GaetanVigner/plugin-sdk']).toEqual({ version: '0.3.0' })
    expect(out.packages['node_modules/vue']).toEqual(lock.packages['node_modules/vue'])
    expect(lock.packages['node_modules/@GaetanVigner/client'].integrity).toBe('sha512-local') // input untouched
  })

  it('maps only NetVue.* to GitHub Packages, with escaped credentials', () => {
    const xml = nugetConfig('bot', 'a&b<c')
    expect(xml).toContain('<package pattern="NetVue.*" />')
    expect(xml).toContain('https://nuget.pkg.github.com/GaetanVigner/index.json')
    expect(xml).toContain('value="a&amp;b&lt;c"')
    expect(xml).not.toContain('F:/NetVue')
  })

  it('points @GaetanVigner at GitHub Packages and keeps its tarball hosts', () => {
    const rc = npmrc('tok')
    expect(rc).toContain('@GaetanVigner:registry=https://npm.pkg.github.com')
    expect(rc).toContain('//npm.pkg.github.com/:_authToken=tok')
    // replace-registry-host=always sent GitHub's tarball URLs to registry.npmjs.org (CI run 45673003923: 404).
    expect(rc).not.toContain('replace-registry-host')
    expect(rc).not.toContain('127.0.0.1')
  })

  it('rewrites the three files of a checkout', () => {
    const root = mkdtempSync(join(tmpdir(), 'ci-'))
    writeFileSync(join(root, 'package-lock.json'), JSON.stringify(lock))
    writeFileSync(join(root, '.npmrc'), '@GaetanVigner:registry=http://127.0.0.1:4873\n')
    writeFileSync(join(root, 'nuget.config'), '<configuration />')

    expect(apply(root, { token: 'tok', user: 'bot' })).toBe(2)
    expect(readFileSync(join(root, '.npmrc'), 'utf8')).toContain('npm.pkg.github.com')
    expect(readFileSync(join(root, 'nuget.config'), 'utf8')).toContain('ClearTextPassword')
    expect(JSON.parse(readFileSync(join(root, 'package-lock.json'), 'utf8')).packages['node_modules/@GaetanVigner/client'].resolved).toBeUndefined()
  })

  it('refuses to run without a token, saying which secret to add', () => {
    expect(() => apply(tmpdir(), { token: '', user: 'bot' })).toThrow(/GITHUB_TOKEN/)
  })
})
