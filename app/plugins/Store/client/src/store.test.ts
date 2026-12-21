import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory, createRouter } from 'vue-router'
import { connectShell, sections } from '@any360/launcher'
import { locale } from '@any360/ui'
import StoreView from './StoreView.vue'
import StoreScreen from './StoreScreen.vue'
import register from './index'
import { jobPercent, jobText, type InstallFolder, type Job, type StoreTitle } from './store'

const title = (over: Partial<StoreTitle>): StoreTitle => ({
  id: 'crackdown', title: 'Crackdown', repo: 'GaetanVigner/CrackdownRewrite', description: 'Pacific City', state: 'available', ...over,
})

const folder = (path: string, over: Partial<InstallFolder> = {}): InstallFolder => ({
  path, kind: 'user', isDefault: false, exists: true, freeBytes: 120e9, games: [], ...over,
})

/** The install folders the fake API starts with: next to the launcher (the default), and Any360's own. */
const startFolders = () => [
  folder('F:\\Any360 Launcher\\Any360Library', { kind: 'launcher', isDefault: true }),
  folder('C:\\Users\\me\\AppData\\Local\\Any360\\titles', { kind: 'any360', games: ['tdu'] }),
]

/** A fake Store API; `jobs` is what GET jobs answers, `created` the folder the folder dialog adds. */
function backend(titles: StoreTitle[], options: { pick?: string | null; jobs?: () => Job[]; problem?: string; created?: string } = {}) {
  const posted: { url: string; body: any }[] = []
  let folders = startFolders()
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const json = (v: unknown) => new Response(JSON.stringify(v))
    if (init?.body) {
      const body = JSON.parse(init.body as string)
      posted.push({ url, body })
      if (url.endsWith('/pick')) return json({ path: options.pick ?? null })
      if (url.endsWith('/folders/add')) {
        if (!options.created) return json({ ok: false, folder: null, folders })
        folders = [...folders, folder(options.created)]
        return json({ ok: true, folder: options.created, folders })
      }
      if (url.endsWith('/folders/remove')) {
        folders = folders.filter(f => f.path !== body.path)
        return json({ ok: true, folders })
      }
      return json({ ok: true })
    }
    if (url === '/api/Store/catalog') return json({ titles, problem: options.problem ?? null, source: 'x' })
    if (url === '/api/Store/jobs') return json(options.jobs?.() ?? [])
    if (url === '/api/Store/folders') return json(folders)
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
  // jsdom has no modal dialogs.
  HTMLDialogElement.prototype.showModal = vi.fn(function (this: HTMLDialogElement) { this.open = true })
  HTMLDialogElement.prototype.close = vi.fn(function (this: HTMLDialogElement) { this.open = false })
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
    expect(host.addRoute).toHaveBeenCalledWith(expect.objectContaining({ path: '/bigpicture/store', meta: { fullscreen: true } }))
    expect(sections.map(s => s.id)).toEqual(['store'])
    expect(sections[0]!.tv).toBe('/bigpicture/store')
  })

  it('in Big Picture: full screen, focus on the first action, Play back to Big Picture with the game, B back', async () => {
    backend([title({ id: 'tdu', title: 'TDU', state: 'installed', version: 'v1' }), title({})])
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ path: '/bigpicture', component: { template: '<div/>' } }, { path: '/bigpicture/store', component: StoreScreen }],
    })
    await router.push('/bigpicture/store')
    const wrapper = mount(StoreScreen, { global: { plugins: [router] }, attachTo: document.body })
    await flushPromises()
    await new Promise(r => setTimeout(r, 150))
    expect(document.documentElement.classList).toContain('any360-tv')
    expect((document.activeElement as HTMLElement).closest('article')).not.toBeNull()
    expect(wrapper.text()).toContain('Retour')

    const play = wrapper.findAll('button').find(b => b.text().includes('Jouer'))!
    await play.trigger('click')
    await flushPromises()
    expect(router.currentRoute.value.fullPath).toBe('/bigpicture?game=tdu')

    await router.push('/bigpicture/store')
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
    await flushPromises()
    expect(router.currentRoute.value.path).toBe('/bigpicture')
    wrapper.unmount()
    expect(document.documentElement.classList).not.toContain('any360-tv')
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

  it('badges each port with its release state, and none when an older catalog has no state', async () => {
    backend([
      title({ id: 'a', releaseState: 'alpha' }),
      title({ id: 'b', releaseState: 'beta' }),
      title({ id: 'c', releaseState: 'release' }),
      title({ id: 'd' }),
    ])
    const { wrapper } = await screen()
    const badges = wrapper.findAll('article').map(card => card.find('[data-release-state]'))
    expect(badges.slice(0, 3).map(b => [b.attributes('data-release-state'), b.text()])).toEqual([
      ['alpha', 'Alpha'], ['beta', 'Bêta'], ['release', 'Version finale'],
    ])
    expect(badges[0]!.classes()).toEqual(expect.arrayContaining(['badge', 'badge-outline', 'badge-warning']))
    expect(badges[3]!.exists()).toBe(false)
  })

  it('shows the banner and the cover when the catalog has them, a drawn cover otherwise', async () => {
    backend([title({ id: 'a', heroUrl: '/hero-a.jpg', coverUrl: '/cover-a.jpg' }), title({ id: 'b', title: 'Bravo' })])
    const { wrapper } = await screen()
    const [withArt, without] = wrapper.findAll('article')
    expect(withArt!.findAll('img').map(i => i.attributes('src'))).toEqual(['/hero-a.jpg', '/cover-a.jpg'])
    expect(without!.find('img').exists()).toBe(false)
    expect(without!.find('svg[aria-label="Bravo"]').exists()).toBe(true)
  })

  it('downloads a port into the folder chosen, next to the launcher by default', async () => {
    const posted = backend([title({})])
    const { wrapper } = await screen()
    await button(wrapper, 'Télécharger').trigger('click')
    await flushPromises()
    expect(posted).toEqual([]) // nothing starts before the folder is chosen
    const radios = wrapper.findAll('input[type="radio"]')
    expect(radios.map(r => (r.element as HTMLInputElement).checked)).toEqual([true, false])
    expect(plain(wrapper.text())).toContain('À côté du launcher · 120 Go libres')
    expect(plain(wrapper.text())).toContain('Dossier Any360 · 120 Go libres · 1 jeu')

    await button(wrapper, 'Installer ici').trigger('click')
    await flushPromises()
    expect(posted).toContainEqual({ url: '/api/Store/install', body: { id: 'crackdown', folder: 'F:\\Any360 Launcher\\Any360Library' } })
  })

  it('creates a folder with the system dialog, selects it, and can remove it while it holds no game', async () => {
    const posted = backend([title({})], { created: 'G:\\Jeux\\Any360Library' })
    const { wrapper } = await screen()
    await button(wrapper, 'Télécharger').trigger('click')
    await flushPromises()
    await button(wrapper, 'Nouveau dossier').trigger('click')
    await flushPromises()
    const radios = wrapper.findAll('input[type="radio"]')
    expect(radios.map(r => (r.element as HTMLInputElement).checked)).toEqual([false, false, true])
    // Only the player's own folder without games can be removed.
    expect(wrapper.findAll('button[aria-label^="Retirer"]').map(b => b.attributes('aria-label'))).toEqual(['Retirer G:\\Jeux\\Any360Library de la liste'])

    await button(wrapper, 'Installer ici').trigger('click')
    await flushPromises()
    expect(posted.at(-1)).toEqual({ url: '/api/Store/install', body: { id: 'crackdown', folder: 'G:\\Jeux\\Any360Library' } })

    await button(wrapper, 'Télécharger').trigger('click')
    await flushPromises()
    await wrapper.find('button[aria-label^="Retirer"]').trigger('click')
    await flushPromises()
    expect(posted.at(-1)).toEqual({ url: '/api/Store/folders/remove', body: { path: 'G:\\Jeux\\Any360Library' } })
    expect(wrapper.findAll('input[type="radio"]')).toHaveLength(2)
  })

  it('downloads a missing port where the game already is, without asking', async () => {
    const posted = backend([title({ state: 'needs-build' })])
    const { wrapper } = await screen()
    await button(wrapper, 'Télécharger').trigger('click')
    await flushPromises()
    expect(posted).toEqual([{ url: '/api/Store/install', body: { id: 'crackdown' } }])
  })

  it('activates in the folder chosen (the port moves there), with the disc chosen in the system dialog', async () => {
    const posted = backend([title({ state: 'needs-disc' })], { pick: 'D:\\ISO\\Crackdown.iso' })
    const { wrapper } = await screen()
    await button(wrapper, 'Activer avec le disque').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('le portage déjà téléchargé y sera déplacé')
    await wrapper.findAll('input[type="radio"]')[1]!.setValue(true)
    await button(wrapper, 'Continuer').trigger('click')
    await flushPromises()
    expect(posted.map(p => p.url)).toEqual(['/api/Store/pick', '/api/Store/activate'])
    expect(posted[1]!.body).toEqual({ id: 'crackdown', path: 'D:\\ISO\\Crackdown.iso', folder: 'C:\\Users\\me\\AppData\\Local\\Any360\\titles' })

    const none = backend([title({ state: 'needs-disc' })], { pick: null })
    const second = await screen()
    await button(second.wrapper, 'Activer avec le disque').trigger('click')
    await flushPromises()
    await button(second.wrapper, 'Continuer').trigger('click')
    await flushPromises()
    expect(none.map(p => p.url)).toEqual(['/api/Store/pick'])
  })

  it('changes the disc of an installed game where it is', async () => {
    const posted = backend([title({ state: 'installed' })], { pick: 'D:\\ISO\\Crackdown.iso' })
    const { wrapper } = await screen()
    await button(wrapper, 'Changer de disque').trigger('click')
    await flushPromises()
    expect(posted.map(p => p.url)).toEqual(['/api/Store/pick', '/api/Store/activate'])
    expect(posted[1]!.body).toEqual({ id: 'crackdown', path: 'D:\\ISO\\Crackdown.iso' })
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
