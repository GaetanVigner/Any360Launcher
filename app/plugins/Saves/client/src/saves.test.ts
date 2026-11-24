import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { connectShell } from '@any360/launcher'
import { locale } from '@any360/ui'
import SavesSection from './SavesSection.vue'
import SavesOptions from './SavesOptions.vue'
import register from './index'
import { formatSize, syncBadge, type SaveState } from './saves'

afterEach(() => vi.unstubAllGlobals())

const game = { id: 'crack down', title: 'Crackdown', state: 'installed' as const }

function backend(state: Partial<SaveState>, result = { ok: true, message: 'Fait.' }) {
  const calls: { url: string; body?: unknown }[] = []
  const full: SaveState = { tracked: true, folder: 'D:/Game/saves', snapshots: [], syncFolder: null, sync: {}, ...state }
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    calls.push({ url, body: init?.body ? JSON.parse(init.body as string) : undefined })
    if (url.startsWith('/api/Saves/state')) return new Response(JSON.stringify(full))
    if (url.startsWith('/api/launcher/options')) return new Response(JSON.stringify({ global: { savesSyncFolder: 'C:/Cloud' }, overrides: {}, arguments: [] }))
    return new Response(JSON.stringify(result))
  }))
  return calls
}

const snapshot = (name: string, reason: string) => ({ name, date: new Date().toISOString(), reason, hash: 'h', size: 4300 })

describe('Saves module', () => {
  it('adds a game section and an Interface option row', () => {
    const host = { registerExtension: vi.fn() }
    register(host as any)
    expect(host.registerExtension).toHaveBeenCalledWith('launcher.game-sections', SavesSection, 20)
    expect(host.registerExtension).toHaveBeenCalledWith('launcher.options.interface', SavesOptions)
  })
})

describe('formatting', () => {
  it('sizes in French units', () => {
    expect(formatSize(512)).toBe('512 o')
    expect(formatSize(4300)).toBe('4,2 Ko')
    expect(formatSize(5 * 1024 * 1024)).toBe('5,0 Mo')
  })

  it('turns the last sync status into a badge', () => {
    expect(syncBadge('uploaded').kind).toBe('badge-success')
    expect(syncBadge('conflict').kind).toBe('badge-warning')
    expect(syncBadge('error').kind).toBe('badge-error')
    expect(syncBadge(null).label).toBe('Jamais synchronisée')
  })
})

describe('SavesSection', () => {
  it('stays hidden for a game without a save folder', async () => {
    backend({ tracked: false })
    const wrapper = mount(SavesSection, { props: { game } })
    await flushPromises()
    expect(wrapper.find('section').exists()).toBe(false)
  })

  it('shows where the saves are, the sync state and the snapshots', async () => {
    const calls = backend({
      syncFolder: 'C:/Cloud',
      sync: { lastStatus: 'uploaded', lastSync: new Date().toISOString() },
      snapshots: [snapshot('2.zip', 'fin de session'), snapshot('1.zip', 'avant la session')],
    })
    const wrapper = mount(SavesSection, { props: { game } })
    await flushPromises()
    expect(calls[0]!.url).toBe('/api/Saves/state?id=crack%20down')
    expect(wrapper.text()).toContain('Synchronisée')
    expect(wrapper.text()).toContain('C:/Cloud')
    expect(wrapper.findAll('.list-row')).toHaveLength(2)
    expect(wrapper.text()).toContain('fin de session')
  })

  it('without a sync folder offers to set one up', async () => {
    backend({})
    const openOptions = vi.fn()
    connectShell({ openOptions, notify: () => {} })
    const wrapper = mount(SavesSection, { props: { game } })
    await flushPromises()
    expect(wrapper.text()).toContain('local uniquement')
    await wrapper.findAll('button').find(b => b.text().includes('Activer la synchro'))!.trigger('click')
    expect(openOptions).toHaveBeenCalled()
  })

  it('restores, snapshots and syncs, reporting the result', async () => {
    const calls = backend({ syncFolder: 'C:/Cloud', snapshots: [snapshot('1.zip', 'manuel')] })
    const notify = vi.fn()
    connectShell({ openOptions: () => {}, notify })
    const wrapper = mount(SavesSection, { props: { game } })
    await flushPromises()

    await wrapper.findAll('button').find(b => b.text().includes('Restaurer'))!.trigger('click')
    await flushPromises()
    await wrapper.findAll('button').find(b => b.text().includes('Instantané'))!.trigger('click')
    await flushPromises()
    await wrapper.findAll('button').find(b => b.text().includes('Synchroniser'))!.trigger('click')
    await flushPromises()

    const posts = calls.filter(c => c.body)
    expect(posts.map(c => c.url)).toEqual(['/api/Saves/restore', '/api/Saves/snapshot', '/api/Saves/sync'])
    expect(posts[0]!.body).toEqual({ id: 'crack down', name: '1.zip' })
    expect(notify).toHaveBeenCalledWith('Fait.', 'success')
  })

  it('cannot restore while the game runs, and shows a conflict', async () => {
    backend({ snapshots: [snapshot('1.zip', 'manuel')], sync: { lastStatus: 'conflict', lastMessage: 'Conflit : …' } })
    const wrapper = mount(SavesSection, { props: { game: { ...game, state: 'running' as const } } })
    await flushPromises()
    expect(wrapper.findAll('button').find(b => b.text().includes('Restaurer'))!.attributes('disabled')).toBeDefined()
    expect(wrapper.get('[role="alert"]').text()).toContain('Conflit')
  })
})

describe('SavesOptions', () => {
  it('shows the sync folder and saves a change, empty meaning local only', async () => {
    const calls = backend({})
    const wrapper = mount(SavesOptions)
    await flushPromises()
    const input = wrapper.get('input')
    expect((input.element as HTMLInputElement).value).toBe('C:/Cloud')

    await input.setValue('  ')
    await input.trigger('change')
    await flushPromises()
    expect(calls.at(-1)!.body).toEqual({ game: null, key: 'savesSyncFolder', value: null })
  })
})

describe('Saves in English', () => {
  it('shows its text and sizes in the current language', async () => {
    locale.value = 'en'
    try {
      expect(formatSize(4300)).toBe('4.2 KB')
      backend({})
      const wrapper = mount(SavesSection, { props: { game } })
      await flushPromises()
      expect(wrapper.text()).toContain('Turn on sync')
    } finally {
      locale.value = 'fr'
    }
  })
})
