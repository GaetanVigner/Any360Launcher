import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { connectShell } from '@any360/launcher'
import { locale } from '@any360/ui'
import ScreenshotsSection from './ScreenshotsSection.vue'
import register from './index'
import { PREVIEW, step, type Screenshot, type ScreenshotList } from './screenshots'

const shot = (n: number): Screenshot => ({
  name: `any360_${n}.png`, url: `/api/launcher/user-image?id=simpsons&path=screenshots%2Fany360_${n}.png&v=${n}`,
  takenAt: new Date(Date.now() - n * 86400_000).toISOString(), bytes: 1000,
})
const game = { id: 'simpsons', title: 'The Simpsons Game', state: 'installed' as const }

/** A fake API: `list` answers GET list (a function so a test can change it), POST open records its body. */
function backend(list: () => ScreenshotList, open: { ok: boolean; error?: string } = { ok: true }) {
  const calls: { url: string; body?: unknown }[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    calls.push({ url, body: init?.body ? JSON.parse(init.body as string) : undefined })
    return new Response(JSON.stringify(url.startsWith('/api/Screenshots/open') ? open : list()))
  }))
  return calls
}

beforeEach(() => connectShell({ openOptions: () => {}, notify: () => {} }))
afterEach(() => vi.unstubAllGlobals())

describe('Screenshots module', () => {
  it('adds the section to game pages, after the achievements', () => {
    const host = { registerExtension: vi.fn() }
    register(host as never)
    expect(host.registerExtension).toHaveBeenCalledWith('launcher.game-sections', ScreenshotsSection, 6)
  })

  it('steps through the screenshots, wrapping around', () => {
    expect(step(0, 1, 3)).toBe(1)
    expect(step(2, 1, 3)).toBe(0)
    expect(step(0, -1, 3)).toBe(2)
    expect(step(0, 1, 0)).toBe(0)
  })

  it('shows the game\'s screenshots, newest first, and their count', async () => {
    const calls = backend(() => ({ items: [shot(1), shot(2), shot(3)], folder: '/ud/screenshots' }))
    const wrapper = mount(ScreenshotsSection, { props: { game } })
    await flushPromises()
    expect(calls[0]!.url).toBe('/api/Screenshots/list?id=simpsons')
    const images = wrapper.findAll('li img')
    expect(images.map(i => i.attributes('src'))).toEqual([shot(1).url, shot(2).url, shot(3).url])
    expect(images[0]!.attributes('loading')).toBe('lazy')
    expect(wrapper.text()).toContain('Captures d’écran')
    expect(wrapper.find('.badge').text()).toBe('3')
  })

  it('shows the newest ones first and all of them on demand', async () => {
    const many = Array.from({ length: PREVIEW + 4 }, (_, i) => shot(i + 1))
    backend(() => ({ items: many, folder: '/ud/screenshots' }))
    const wrapper = mount(ScreenshotsSection, { props: { game } })
    await flushPromises()
    expect(wrapper.findAll('li')).toHaveLength(PREVIEW)
    await wrapper.findAll('button').find(b => b.text().includes('Tout voir (12)'))!.trigger('click')
    expect(wrapper.findAll('li')).toHaveLength(PREVIEW + 4)
  })

  it('opens one in the viewer, steps with the arrows and the buttons, closes with Échap', async () => {
    backend(() => ({ items: [shot(1), shot(2), shot(3)], folder: '/ud/screenshots' }))
    // The viewer is teleported to the page's body: rendered in place here to be found.
    const wrapper = mount(ScreenshotsSection, { props: { game }, attachTo: document.body, global: { stubs: { teleport: true } } })
    await flushPromises()
    await wrapper.findAll('li button')[1]!.trigger('click')
    const viewer = () => wrapper.find('[role="dialog"]')
    expect(viewer().attributes('aria-label')).toBe('any360_2.png')
    expect(viewer().text()).toContain('2 / 3')
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }))
    await flushPromises()
    expect(viewer().attributes('aria-label')).toBe('any360_3.png')
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }))
    await flushPromises()
    expect(viewer().attributes('aria-label')).toBe('any360_1.png') // wraps
    await viewer().find('button[aria-label="Précédente"]').trigger('click')
    expect(viewer().attributes('aria-label')).toBe('any360_3.png')
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
    await flushPromises()
    expect(viewer().exists()).toBe(false)
    wrapper.unmount()
  })

  it('says how to take one when there are none, and opens the folder', async () => {
    const calls = backend(() => ({ items: [], folder: '/ud/screenshots' }))
    const wrapper = mount(ScreenshotsSection, { props: { game } })
    await flushPromises()
    expect(wrapper.text()).toContain('F5')
    expect(wrapper.find('li').exists()).toBe(false)
    await wrapper.findAll('button').find(b => b.text().includes('Ouvrir le dossier'))!.trigger('click')
    await flushPromises()
    expect(calls.at(-1)).toEqual({ url: '/api/Screenshots/open', body: { id: 'simpsons' } })
  })

  it('tells why the folder could not be opened', async () => {
    const notify = vi.fn()
    connectShell({ openOptions: () => {}, notify })
    backend(() => ({ items: [], folder: '/ud/screenshots' }), { ok: false, error: 'xdg-open did not start' })
    const wrapper = mount(ScreenshotsSection, { props: { game } })
    await flushPromises()
    await wrapper.findAll('button').find(b => b.text().includes('Ouvrir le dossier'))!.trigger('click')
    await flushPromises()
    expect(notify).toHaveBeenCalledWith('xdg-open did not start', 'error')
  })

  it('stays hidden for a game with no user data folder or when the core is unreachable', async () => {
    backend(() => ({ items: [], folder: null }))
    const wrapper = mount(ScreenshotsSection, { props: { game } })
    await flushPromises()
    expect(wrapper.find('section').exists()).toBe(false)
    vi.stubGlobal('fetch', vi.fn(async () => { throw new TypeError('offline') }))
    const offline = mount(ScreenshotsSection, { props: { game } })
    await flushPromises()
    expect(offline.find('section').exists()).toBe(false)
  })

  it('reads them again after a session, and starts over for another game', async () => {
    let items = [shot(1)]
    backend(() => ({ items, folder: '/ud/screenshots' }))
    const wrapper = mount(ScreenshotsSection, { props: { game: { ...game, state: 'running' as const } } })
    await flushPromises()
    expect(wrapper.findAll('li')).toHaveLength(1)
    items = [shot(1), shot(2)]
    await wrapper.setProps({ game: { ...game, state: 'installed' as const, screenshots: 2 } })
    await flushPromises()
    expect(wrapper.findAll('li')).toHaveLength(2)
  })

  it('speaks English when the launcher does', async () => {
    locale.value = 'en'
    try {
      backend(() => ({ items: [], folder: '/ud/screenshots' }))
      const wrapper = mount(ScreenshotsSection, { props: { game } })
      await flushPromises()
      expect(wrapper.find('h2').text()).toBe('Screenshots')
      expect(wrapper.text()).toContain('No screenshots yet: in game, F5 saves the current image.')
    } finally {
      locale.value = 'fr'
    }
  })
})
