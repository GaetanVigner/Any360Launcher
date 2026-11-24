import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { locale } from '@any360/ui'
import UpdatesSection from './UpdatesSection.vue'
import register from './index'

afterEach(() => vi.unstubAllGlobals())

const game = { id: 'crack down', title: 'Crackdown', state: 'installed' as const, repo: 'o/r' }

describe('GitHubUpdates module', () => {
  it('adds a section to game pages', () => {
    const host = { registerExtension: vi.fn() }
    register(host as any)
    expect(host.registerExtension).toHaveBeenCalledWith('launcher.game-sections', UpdatesSection, 10)
  })
})

describe('UpdatesSection', () => {
  it('asks the module route for the game, shows skeletons then the timeline', async () => {
    const fetch = vi.fn(async () => new Response(JSON.stringify([{ version: 'v1', date: 'd', title: 't', notes: [] }])))
    vi.stubGlobal('fetch', fetch)
    const wrapper = mount(UpdatesSection, { props: { game } })
    expect(wrapper.findAll('.skeleton')).toHaveLength(3)
    await flushPromises()
    expect(fetch).toHaveBeenCalledWith('/api/GitHubUpdates/releases?id=crack%20down')
    expect(wrapper.text()).toContain('v1')
  })

  it('says there is no public release when the list is empty or the call fails', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => { throw new TypeError('offline') }))
    const wrapper = mount(UpdatesSection, { props: { game } })
    await flushPromises()
    expect(wrapper.text()).toContain('Aucune release publique sur o/r')
  })

  it('reloads when the page shows another game', async () => {
    const fetch = vi.fn(async () => new Response('[]'))
    vi.stubGlobal('fetch', fetch)
    const wrapper = mount(UpdatesSection, { props: { game } })
    await flushPromises()
    await wrapper.setProps({ game: { ...game, id: 'other' } })
    await flushPromises()
    expect(fetch).toHaveBeenCalledTimes(2)
  })

  it('speaks English when the launcher does', async () => {
    locale.value = 'en'
    try {
      vi.stubGlobal('fetch', vi.fn(async () => new Response('[]')))
      const wrapper = mount(UpdatesSection, { props: { game } })
      await flushPromises()
      expect(wrapper.find('h2').text()).toBe('Updates')
      expect(wrapper.text()).toContain('No public releases on o/r.')
    } finally {
      locale.value = 'fr'
    }
  })
})
