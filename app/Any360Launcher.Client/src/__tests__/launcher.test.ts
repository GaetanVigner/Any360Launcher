import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { locale, type Game } from '@any360/ui'
import * as launcher from '../launcher'

/** A fake backend: answers each path with a JSON body and records the requests. */
function backend(routes: Record<string, unknown | ((body: any) => unknown)>) {
  const calls: { url: string; body?: any }[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const body = init?.body ? JSON.parse(init.body as string) : undefined
    calls.push({ url, body })
    const path = url.split('?')[0]!
    if (!(path in routes)) {
      throw new TypeError('Failed to fetch')
    }
    const answer = routes[path]
    return new Response(JSON.stringify(typeof answer === 'function' ? (answer as (b: any) => unknown)(body) : answer))
  }))
  return calls
}

const crackdown: Game = { id: 'crackdown', title: 'Crackdown', state: 'installed' }

beforeEach(() => {
  launcher.games.value = []
  launcher.status.loading = true
  launcher.status.error = null
  launcher.sections.splice(0)
})

afterEach(() => {
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

describe('relativeDate', () => {
  it('is empty without a date', () => {
    expect(launcher.relativeDate(null)).toBeUndefined()
    expect(launcher.relativeDate(undefined)).toBeUndefined()
  })

  it('speaks French relative to now', () => {
    const ago = (seconds: number) => new Date(Date.now() - seconds * 1000).toISOString()
    expect(launcher.relativeDate(ago(5))).toBe('à l’instant')
    expect(launcher.relativeDate(ago(86400))).toBe('hier')
    expect(launcher.relativeDate(ago(3 * 86400))).toBe('il y a 3 jours')
    expect(launcher.relativeDate(ago(2 * 3600))).toBe('il y a 2 heures')
  })
})

describe('registerSection', () => {
  it('adds each tab once, in order', () => {
    launcher.registerSection({ id: 'store', label: 'Boutique', to: '/store', order: 5 })
    launcher.registerSection({ id: 'library', label: 'Bibliothèque', to: '/', order: 0 })
    launcher.registerSection({ id: 'library', label: 'Doublon', to: '/x' })
    expect(launcher.sections.map(s => s.label)).toEqual(['Bibliothèque', 'Boutique'])
  })
})

describe('refresh', () => {
  it('loads games and turns lastPlayed into a relative date', async () => {
    backend({ '/api/launcher/games': [{ ...crackdown, lastPlayed: new Date(Date.now() - 86400_000).toISOString() }] })
    await launcher.refresh()
    expect(launcher.status.loading).toBe(false)
    expect(launcher.games.value[0]!.lastPlayed).toBe('hier')
  })

  it('keeps artwork URLs and drops missing ones, so covers fall back to generated ones', async () => {
    backend({ '/api/launcher/games': [{ ...crackdown, coverUrl: '/api/launcher/art?id=crackdown&kind=cover', heroUrl: null }] })
    await launcher.refresh()
    expect(launcher.games.value[0]!.coverUrl).toBe('/api/launcher/art?id=crackdown&kind=cover')
    expect(launcher.games.value[0]!.heroUrl).toBeUndefined()
  })

  it('reports an unreachable backend instead of throwing', async () => {
    backend({})
    await launcher.refresh()
    expect(launcher.status.loading).toBe(false)
    expect(launcher.status.error).toMatch(/^Jeux indisponibles/)
  })

  it('polls while a game runs, and stops once it ended', async () => {
    vi.useFakeTimers()
    let state = 'running'
    const calls = backend({ '/api/launcher/games': () => [{ ...crackdown, state }] })
    await launcher.refresh()
    expect(calls).toHaveLength(1)

    state = 'installed'
    await vi.advanceTimersByTimeAsync(3000)
    expect(calls).toHaveLength(2)
    await vi.advanceTimersByTimeAsync(10000)
    expect(calls).toHaveLength(2)
  })
})

describe('launch', () => {
  it('posts the id, tells the user and refreshes', async () => {
    const notify = vi.fn()
    launcher.connectShell({ openOptions: () => {}, notify })
    const calls = backend({ '/api/launcher/launch': { started: true }, '/api/launcher/games': [crackdown] })

    expect(await launcher.launch(crackdown)).toBe(true)
    expect(calls[0]).toEqual({ url: '/api/launcher/launch', body: { id: 'crackdown' } })
    expect(notify).toHaveBeenCalledWith('Crackdown est lancé.', 'success')
    expect(calls.at(-1)!.url).toBe('/api/launcher/games')
  })

  it('shows the core error when the game cannot start', async () => {
    const notify = vi.fn()
    launcher.connectShell({ openOptions: () => {}, notify })
    backend({ '/api/launcher/launch': { started: false, error: 'Exécutable introuvable' }, '/api/launcher/games': [crackdown] })

    expect(await launcher.launch(crackdown)).toBe(false)
    expect(notify).toHaveBeenCalledWith('Exécutable introuvable', 'error')
  })
})

describe('options', () => {
  it('reads global or per-game options', async () => {
    const calls = backend({ '/api/launcher/options': { global: { fpsLimit: '60' }, overrides: {}, arguments: [] } })
    expect((await launcher.getOptions()).global.fpsLimit).toBe('60')
    await launcher.getOptions('a b')
    expect(calls.map(c => c.url)).toEqual(['/api/launcher/options', '/api/launcher/options?game=a%20b'])
  })

  it('writes a global value, an override, or a reset', async () => {
    const calls = backend({ '/api/launcher/options': {} })
    await launcher.setOption(undefined, 'fpsLimit', '120')
    await launcher.setOption('crackdown', 'fpsLimit', null)
    expect(calls.map(c => c.body)).toEqual([
      { game: null, key: 'fpsLimit', value: '120' },
      { game: 'crackdown', key: 'fpsLimit', value: null },
    ])
  })
})

describe('getEnvironment', () => {
  it('reads where the launcher runs, or null when the core is unreachable', async () => {
    backend({ '/api/launcher/environment': { edition: 'Steam', os: 'linux', steam: true, tv: true } })
    expect(await launcher.getEnvironment()).toMatchObject({ edition: 'Steam', tv: true })
    backend({})
    expect(await launcher.getEnvironment()).toBeNull()
  })
})

describe('shell', () => {
  it('routes options and toasts to the handlers the app connected', () => {
    const openOptions = vi.fn()
    const notify = vi.fn()
    launcher.connectShell({ openOptions, notify })
    launcher.openOptions(crackdown, 'controls')
    launcher.notify('Salut')
    expect(openOptions).toHaveBeenCalledWith(crackdown, 'controls')
    expect(notify).toHaveBeenCalledWith('Salut', 'info')
  })
})

describe('disc activation', () => {
  const job = (status: launcher.Job['status'], message: string | null = null): launcher.Job =>
    ({ titleId: 'crackdown', kind: 'activate', phase: 'Copie des fichiers du jeu', done: 2 ** 30, total: 4 * 2 ** 30, status, message })

  it('picks the disc, starts the copy and follows it to the end', async () => {
    const notify = vi.fn()
    launcher.connectShell({ openOptions: () => {}, notify })
    const states = [job('running'), job('done', 'Crackdown activé : 10 fichiers, 50 succès.')]
    const calls = backend({
      '/api/launcher/pick': { path: 'D:\ISO\Crackdown.iso' },
      '/api/launcher/activate': { started: true },
      '/api/launcher/jobs': () => [states.length > 1 ? states.shift() : states[0]],
      '/api/launcher/games': [{ ...crackdown }],
    })
    vi.useFakeTimers()
    const done = launcher.activate({ ...crackdown, state: 'needs-disc' })
    await vi.advanceTimersByTimeAsync(1000)
    expect(await done).toBe(true)
    expect(calls.find(c => c.url === '/api/launcher/activate')!.body).toEqual({ id: 'crackdown', path: 'D:\ISO\Crackdown.iso' })
    expect(launcher.activations.crackdown!.status).toBe('done')
    expect(notify).toHaveBeenCalledWith('Crackdown activé : 10 fichiers, 50 succès.', 'success')
    expect(launcher.games.value[0]!.state).toBe('installed')
  })

  it('does nothing when the dialog is cancelled, and says why the core refused', async () => {
    const notify = vi.fn()
    launcher.connectShell({ openOptions: () => {}, notify })
    let calls = backend({ '/api/launcher/pick': { path: null } })
    expect(await launcher.activate(crackdown)).toBe(false)
    expect(calls.map(c => c.url)).toEqual(['/api/launcher/pick'])

    calls = backend({ '/api/launcher/activate': { started: false, error: 'Choisissez l’image du disque.' } })
    expect(await launcher.activateFrom(crackdown, ' ')).toBe(false)
    expect(notify).toHaveBeenCalledWith('Choisissez l’image du disque.', 'error')
  })

  it('reports a failed copy, forgets a game with no job, and cancels', async () => {
    const notify = vi.fn()
    launcher.connectShell({ openOptions: () => {}, notify })
    let jobs = [job('error', 'Ce disque n’est pas la bonne version')]
    const calls = backend({ '/api/launcher/jobs': () => jobs, '/api/launcher/games': [], '/api/launcher/cancel': { started: true } })
    expect((await launcher.followActivation('crackdown'))?.status).toBe('error')
    expect(notify).toHaveBeenCalledWith('Ce disque n’est pas la bonne version', 'error')
    jobs = []
    expect(await launcher.followActivation('crackdown')).toBeUndefined()
    expect(launcher.activations.crackdown).toBeUndefined()

    await launcher.cancelActivation('crackdown')
    expect(calls.at(-1)).toEqual({ url: '/api/launcher/cancel', body: { id: 'crackdown' } })
  })

  it("writes progress in GB or MB, in the launcher's language", () => {
    // Intl separates a number from its unit with a (narrow) no-break space.
    expect(launcher.jobText(job('running')).replace(/\s/g, ' ')).toBe('Copie des fichiers du jeu — 1,0 Go / 4,0 Go')
    locale.value = 'en'
    try {
      expect(launcher.jobText(job('running')).replace(/\s/g, ' ')).toBe('Copie des fichiers du jeu — 1.0 GB / 4.0 GB')
      expect(launcher.relativeDate(new Date(Date.now() - 86400_000).toISOString())).toBe('yesterday')
    } finally {
      locale.value = 'fr'
    }
    expect(launcher.jobPercent(job('running'))).toBe(25)
    expect(launcher.jobPercent({ ...job('running'), total: 0 })).toBeUndefined()
  })
})
