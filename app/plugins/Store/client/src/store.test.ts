import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory, createRouter } from 'vue-router'
import { connectShell, sections } from '@any360/launcher'
import { locale } from '@any360/ui'
import StoreView from './StoreView.vue'
import register from './index'
import { jobPercent, jobText, type Job, type StoreTitle } from './store'

const title = (over: Partial<StoreTitle>): StoreTitle => ({
  id: 'crackdown', title: 'Crackdown', repo: 'GaetanVigner/CrackdownRewrite', description: 'Pacific City', state: 'available', ...over,
})

/** A fake Store API; `jobs` is what GET jobs answers. */
function backend(titles: StoreTitle[], options: { pick?: string | null; jobs?: () => Job[]; problem?: string } = {}) {
  const posted: { url: string; body: any }[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const json = (v: unknown) => new Response(JSON.stringify(v))
    if (init?.body) {
      const body = JSON.parse(init.body as string)
      posted.push({ url, body })
      if (url.endsWith('/pick')) return json({ path: options.pick ?? null })
      return json({ ok: true })
    }
    if (url === '/api/Store/catalog') return json({ titles, problem: options.problem ?? null, source: 'x' })
    if (url === '/api/Store/jobs') return json(options.jobs?.() ?? [])
    return json([])
  }))
  return posted
}

async function screen() {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/store', component: StoreView }, { path: '/game/:id', name: 'game', component: { template: '<div/>' } }],
  })
  await router.push('/store')
  const wrapper = mount(StoreView, { global: { plugins: [router] } })
  await flushPromises()
  return { wrapper, router }
}

/** Intl puts (narrow) no-break spaces before units; the expectations use plain ones. */
const plain = (text: string) => text.replace(/[  ]/g, ' ')

const button = (wrapper: any, text: string) => wrapper.findAll('button').find((b: any) => b.text().includes(text))

beforeEach(() => {
  sections.splice(0)
  connectShell({ openOptions: () => {}, notify: () => {} })
})
afterEach(() => {
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

describe('Store module', () => {
  it('adds the Magasin tab and its route', () => {
    const host = { addRoute: vi.fn() }
    register(host as any)
    expect(host.addRoute).toHaveBeenCalledWith(expect.objectContaining({ path: '/store' }))
    expect(sections.map(s => s.id)).toEqual(['store'])
  })
})

describe('job text', () => {
  it('shows the phase and the bytes, or just the phase', () => {
    const job: Job = { titleId: 'a', kind: 'activate', phase: 'Copie', done: 2 ** 30, total: 6 * 2 ** 30, status: 'running' }
    expect(plain(jobText(job))).toBe('Copie — 1,0 Go / 6,0 Go')
    expect(jobPercent(job)).toBe(17)
    expect(plain(jobText({ ...job, total: 50 * 2 ** 20, done: 10 * 2 ** 20 }))).toBe('Copie — 10 Mo / 50 Mo')
    expect(jobText({ ...job, total: 0 })).toBe('Copie')
    expect(jobPercent({ ...job, total: 0 })).toBeUndefined()
  })
})

describe('StoreView', () => {
  it('lists every title with its state and its next step', async () => {
    backend([
      title({ id: 'a', title: 'Alpha', state: 'available' }),
      title({ id: 'b', title: 'Bravo', state: 'needs-disc' }),
      title({ id: 'c', title: 'Charlie', state: 'installed', version: 'v1.0' }),
    ])
    const { wrapper } = await screen()
    const cards = wrapper.findAll('article')
    expect(cards).toHaveLength(3)
    expect(cards[0]!.text()).toContain('Télécharger')
    expect(cards[1]!.text()).toContain('Activer avec le disque')
    expect(cards[1]!.text()).toContain('Disque requis')
    expect(cards[2]!.text()).toContain('Jouer')
    expect(cards[2]!.text()).toContain('v1.0')
  })

  it('shows the banner and the cover when the catalog has them, a drawn cover otherwise', async () => {
    backend([title({ id: 'a', heroUrl: '/hero-a.jpg', coverUrl: '/cover-a.jpg' }), title({ id: 'b', title: 'Bravo' })])
    const { wrapper } = await screen()
    const [withArt, without] = wrapper.findAll('article')
    expect(withArt!.findAll('img').map(i => i.attributes('src'))).toEqual(['/hero-a.jpg', '/cover-a.jpg'])
    expect(without!.find('img').exists()).toBe(false)
    expect(without!.find('svg[aria-label="Bravo"]').exists()).toBe(true)
  })

  it('downloads a port', async () => {
    const posted = backend([title({})])
    const { wrapper } = await screen()
    await button(wrapper, 'Télécharger').trigger('click')
    await flushPromises()
    expect(posted).toContainEqual({ url: '/api/Store/install', body: { id: 'crackdown' } })
  })

  it('activates with the disc chosen in the system dialog, and does nothing when cancelled', async () => {
    const posted = backend([title({ state: 'needs-disc' })], { pick: 'D:\\ISO\\Crackdown.iso' })
    const { wrapper } = await screen()
    await button(wrapper, 'Activer avec le disque').trigger('click')
    await flushPromises()
    expect(posted.map(p => p.url)).toEqual(['/api/Store/pick', '/api/Store/activate'])
    expect(posted[1]!.body).toEqual({ id: 'crackdown', path: 'D:\\ISO\\Crackdown.iso' })

    const none = backend([title({ state: 'needs-disc' })], { pick: null })
    const second = await screen()
    await button(second.wrapper, 'Activer avec le disque').trigger('click')
    await flushPromises()
    expect(none.map(p => p.url)).toEqual(['/api/Store/pick'])
  })

  it('follows a running job, can cancel it, and reloads when it ends', async () => {
    vi.useFakeTimers()
    let status: Job['status'] = 'running'
    const job = (): Job => ({ titleId: 'crackdown', kind: 'activate', phase: 'Copie des fichiers du jeu', done: 3 * 2 ** 30, total: 6 * 2 ** 30, status, message: status === 'done' ? 'Crackdown activé' : null })
    const notify = vi.fn()
    connectShell({ openOptions: () => {}, notify })
    const posted = backend([title({ state: 'needs-disc', job: job() })], { jobs: () => [job()] })
    const { wrapper } = await screen()

    expect(plain(wrapper.text())).toContain('Copie des fichiers du jeu — 3,0 Go / 6,0 Go')
    expect(wrapper.find('progress').attributes('value')).toBe('50')
    await wrapper.get('button[aria-label="Annuler"]').trigger('click')
    expect(posted).toContainEqual({ url: '/api/Store/cancel', body: { id: 'crackdown' } })

    status = 'done'
    await vi.advanceTimersByTimeAsync(1000)
    await flushPromises()
    expect(notify).toHaveBeenCalledWith('Crackdown activé', 'success')
  })

  it('shows why a job failed, and catalog problems', async () => {
    backend([title({ state: 'needs-disc', job: { titleId: 'crackdown', kind: 'activate', phase: '', done: 0, total: 0, status: 'error', message: 'Ce disque n’est pas la bonne version' } })],
      { problem: 'Catalogue injoignable (dernière version connue affichée)' })
    const { wrapper } = await screen()
    expect(wrapper.text()).toContain('Ce disque n’est pas la bonne version')
    expect(wrapper.text()).toContain('Catalogue injoignable')
  })

  it('opens the game page of an installed title', async () => {
    backend([title({ state: 'installed' })])
    const { wrapper, router } = await screen()
    await button(wrapper, 'Jouer').trigger('click')
    await flushPromises()
    expect(router.currentRoute.value.fullPath).toBe('/game/crackdown')
  })
})

describe('Store in English', () => {
  it('shows its text in the current language', async () => {
    locale.value = 'en'
    try {
      backend([title({ state: 'needs-disc' })])
      const { wrapper } = await screen()
      expect(wrapper.text()).toContain('Activate with disc')
      expect(wrapper.text()).toContain('Disc required')
      register({ addRoute: vi.fn() } as any)
      expect(sections.find(s => s.id === 'store')!.label).toBe('Store')
    } finally {
      locale.value = 'fr'
    }
  })
})
