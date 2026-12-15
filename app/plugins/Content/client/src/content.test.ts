import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { connectShell } from '@any360/launcher'
import { locale } from '@any360/ui'
import ContentSection from './ContentSection.vue'
import register from './index'
import { sizeText, type ContentList, type Pack } from './content'

const fourPlay: Pack = {
  contentId: 'E4DDBC100F97B6954B84E82ED807E79B5A4314C0', name: 'Four-Play Pack', installed: true, bytes: 300 * 2 ** 20,
  known: true, requiresTitleUpdate: false,
}
const freeForAll: Pack = {
  contentId: 'AA10729E62721B4EAF674486684E31CD9B94AC4F', name: 'Free-For-All Pack', installed: false, bytes: 0,
  known: true, requiresTitleUpdate: true,
}
const list = (packs: Pack[], extra: Partial<ContentList> = {}): ContentList =>
  ({ supported: true, folder: '/ud/0000000000000000/4D5307DC/00000002', running: false, packs, ...extra })
const game = { id: 'crackdown', title: 'Crackdown', state: 'installed' as const }

interface Api {
  list: () => ContentList
  pick?: string | null
  install?: { ok: boolean; error?: string }
  remove?: { ok: boolean; error?: string }
  /** The install's states, one per poll (the last repeats). */
  jobs?: unknown[]
}

/** A fake Content API; records each request (url and JSON body). */
function backend(api: Api) {
  const calls: { url: string; body?: unknown }[] = []
  let poll = 0
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    calls.push({ url, body: init?.body ? JSON.parse(init.body as string) : undefined })
    const answer = (value: unknown) => new Response(JSON.stringify(value))
    if (url.startsWith('/api/Content/list')) return answer(api.list())
    if (url === '/api/Content/pick') return answer({ path: api.pick ?? null })
    if (url === '/api/Content/install') return answer(api.install ?? { ok: true })
    if (url === '/api/Content/remove') return answer(api.remove ?? { ok: true })
    if (url === '/api/Content/cancel') return answer({ ok: true })
    if (url.startsWith('/api/Content/job')) {
      const jobs = api.jobs ?? [null]
      return answer(jobs[Math.min(poll++, jobs.length - 1)])
    }
    return answer([]) // /api/launcher/games (refresh)
  }))
  return calls
}

const job = (status: string, done = 0, message: string | null = null) =>
  ({ titleId: 'crackdown', kind: 'dlc', phase: 'Installation', done, total: 100 * 2 ** 20, status, message })

beforeEach(() => connectShell({ openOptions: () => {}, notify: () => {} }))
afterEach(() => vi.unstubAllGlobals())

describe('Content module', () => {
  it('adds the section to game pages, after the screenshots', () => {
    const host = { registerExtension: vi.fn() }
    register(host as never)
    expect(host.registerExtension).toHaveBeenCalledWith('launcher.game-sections', ContentSection, 7)
  })

  it('lists installed packs with their size and known packs that are not installed', async () => {
    const calls = backend({ list: () => list([fourPlay, freeForAll]) })
    const wrapper = mount(ContentSection, { props: { game } })
    await flushPromises()
    expect(calls[0]!.url).toBe('/api/Content/list?id=crackdown')
    expect(wrapper.find('h2').text()).toBe('Contenu téléchargeable')
    const rows = wrapper.findAll('li')
    expect(rows).toHaveLength(2)
    expect(rows[0]!.text()).toContain('Four-Play Pack')
    expect(rows[0]!.text()).toContain(`Installé · ${sizeText(300 * 2 ** 20)}`)
    expect(rows[1]!.text()).toContain('mise à jour du titre')
    expect(rows[1]!.find('button').exists()).toBe(false) // nothing to remove
    expect(wrapper.find('.badge').text()).toBe('1')
  })

  it('adds a package from a file and follows the install to its end', async () => {
    const notify = vi.fn()
    connectShell({ openOptions: () => {}, notify })
    let packs = [freeForAll]
    const calls = backend({
      list: () => list(packs),
      pick: 'D:/dlc/E4DDBC100F97B6954B84E82ED807E79B5A4314C0',
      jobs: [null, job('running', 50 * 2 ** 20), job('done', 100 * 2 ** 20, 'Four-Play Pack installé.')],
    })
    const wrapper = mount(ContentSection, { props: { game } })
    await flushPromises()
    packs = [fourPlay, freeForAll]
    await wrapper.findAll('button').find(b => b.text().includes('Ajouter depuis un fichier'))!.trigger('click')
    await flushPromises()
    expect(calls.find(c => c.url === '/api/Content/install')!.body)
      .toEqual({ id: 'crackdown', path: 'D:/dlc/E4DDBC100F97B6954B84E82ED807E79B5A4314C0' })
    await vi.waitFor(() => expect(notify).toHaveBeenCalledWith('Four-Play Pack installé.', 'success'), { timeout: 3000 })
    await flushPromises()
    expect(wrapper.find('[data-content-job]').exists()).toBe(false)
    expect(wrapper.findAll('li')[0]!.text()).toContain('Four-Play Pack')
  })

  it('says why a package was refused, and does nothing when the dialog is cancelled', async () => {
    const notify = vi.fn()
    connectShell({ openOptions: () => {}, notify })
    const api: Api = { list: () => list([]), pick: null }
    const calls = backend(api)
    const wrapper = mount(ContentSection, { props: { game } })
    await flushPromises()
    expect(wrapper.text()).toContain('Aucun contenu additionnel installé')
    const add = () => wrapper.findAll('button').find(b => b.text().includes('Ajouter depuis un fichier'))!
    await add().trigger('click')
    await flushPromises()
    expect(calls.some(c => c.url === '/api/Content/install')).toBe(false)
    api.pick = 'D:/other'
    api.install = { ok: false, error: 'Ce paquet est pour un autre jeu.' }
    await add().trigger('click')
    await flushPromises()
    expect(notify).toHaveBeenCalledWith('Ce paquet est pour un autre jeu.', 'error')
  })

  it('removes a pack only after the confirmation', async () => {
    const notify = vi.fn()
    connectShell({ openOptions: () => {}, notify })
    const calls = backend({ list: () => list([fourPlay]) })
    const wrapper = mount(ContentSection, { props: { game } })
    await flushPromises()
    await wrapper.find('button[aria-label="Retirer Four-Play Pack"]').trigger('click')
    expect(wrapper.text()).toContain('Vos sauvegardes sont conservées')
    await wrapper.findAll('button').find(b => b.text() === 'Garder')!.trigger('click')
    expect(calls.some(c => c.url === '/api/Content/remove')).toBe(false)
    await wrapper.find('button[aria-label="Retirer Four-Play Pack"]').trigger('click')
    await wrapper.findAll('button').find(b => b.text() === 'Retirer')!.trigger('click')
    await flushPromises()
    expect(calls.find(c => c.url === '/api/Content/remove')!.body).toEqual({ id: 'crackdown', contentId: fourPlay.contentId })
    expect(notify).toHaveBeenCalledWith('Four-Play Pack retiré.', 'success')
  })

  it('changes nothing while the game runs', async () => {
    backend({ list: () => list([fourPlay], { running: true }) })
    const wrapper = mount(ContentSection, { props: { game } })
    await flushPromises()
    expect(wrapper.findAll('button').find(b => b.text().includes('Ajouter'))!.attributes('disabled')).toBeDefined()
    expect(wrapper.find('button[aria-label="Retirer Four-Play Pack"]').attributes('disabled')).toBeDefined()
    expect(wrapper.text()).toContain('Le jeu est lancé')
  })

  it('stays hidden for a game it cannot serve, unless the game has known packs, then says why', async () => {
    backend({ list: () => ({ supported: false, reason: 'Pas de dossier.', running: false, packs: [] }) })
    const hidden = mount(ContentSection, { props: { game } })
    await flushPromises()
    expect(hidden.find('section').exists()).toBe(false)
    backend({ list: () => ({ supported: false, reason: 'Pas d’ID de titre.', running: false, packs: [freeForAll] }) })
    const shown = mount(ContentSection, { props: { game } })
    await flushPromises()
    expect(shown.text()).toContain('Pas d’ID de titre.')
    expect(shown.findAll('button').some(b => b.text().includes('Ajouter'))).toBe(false)
    vi.stubGlobal('fetch', vi.fn(async () => { throw new TypeError('offline') }))
    const offline = mount(ContentSection, { props: { game } })
    await flushPromises()
    expect(offline.find('section').exists()).toBe(false)
  })

  it('speaks English when the launcher does', async () => {
    locale.value = 'en'
    try {
      backend({ list: () => list([]) })
      const wrapper = mount(ContentSection, { props: { game } })
      await flushPromises()
      expect(wrapper.find('h2').text()).toBe('Downloadable content')
      expect(wrapper.text()).toContain('Add from a file…')
    } finally {
      locale.value = 'fr'
    }
  })
})
