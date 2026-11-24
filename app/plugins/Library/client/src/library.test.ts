import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory, createRouter } from 'vue-router'
import { games, sections, status } from '@any360/launcher'
import { locale } from '@any360/ui'
import LibraryHome from './LibraryHome.vue'
import register from './index'

async function home() {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<div/>' } },
      { path: '/game/:id', name: 'game', component: { template: '<div/>' } },
    ],
  })
  await router.push('/')
  const wrapper = mount(LibraryHome, { global: { plugins: [router] } })
  return { wrapper, router }
}

beforeEach(() => {
  games.value = []
  status.loading = false
  status.error = null
  sections.splice(0)
})

describe('Library module', () => {
  it('registers the home, the game sidebar and the Bibliothèque tab', () => {
    const host = { overrideComponent: vi.fn() }
    register(host as any)
    expect(host.overrideComponent.mock.calls.map(c => c[0])).toEqual(['LauncherHome', 'GameSidebar'])
    expect(sections.map(s => s.id)).toEqual(['library'])
  })
})

describe('LibraryHome', () => {
  it('shows skeletons while loading and the error when the core is unreachable', async () => {
    status.loading = true
    expect((await home()).wrapper.findAll('.skeleton').length).toBeGreaterThan(0)
    status.loading = false
    status.error = 'Jeux indisponibles : x'
    expect((await home()).wrapper.get('[role="alert"]').text()).toContain('Jeux indisponibles')
  })

  it('explains how to add games when the library is empty, and opens Ajouter un jeu', async () => {
    HTMLDialogElement.prototype.showModal = vi.fn()
    const { wrapper } = await home()
    expect(wrapper.text()).toContain('Votre bibliothèque est vide')
    vi.stubGlobal('fetch', vi.fn(async () => new Response('[]')))
    await wrapper.findAll('button').find(b => b.text().includes('Ajouter un jeu'))!.trigger('click')
    await flushPromises()
    expect(HTMLDialogElement.prototype.showModal).toHaveBeenCalled()
    vi.unstubAllGlobals()
  })

  it('shows recent games in a shelf and every game in the grid', async () => {
    games.value = [
      { id: 'a', title: 'Alpha', state: 'installed', lastPlayed: 'hier' },
      { id: 'b', title: 'Bravo', state: 'installed' },
    ]
    const { wrapper } = await home()
    expect(wrapper.text()).toContain('Récents')
    expect(wrapper.text()).toContain('Tous les jeux (2)')
  })

  it('filters the grid from the sidebar search and opens a game page', async () => {
    games.value = [
      { id: 'a', title: 'Alpha', state: 'installed' },
      { id: 'b', title: 'Bravo', state: 'installed' },
    ]
    const { wrapper, router } = await home()
    await wrapper.get('input[type="search"]').setValue('brav')
    expect(wrapper.text()).toContain('Tous les jeux (1)')

    await wrapper.get('main .grid button[data-nav]').trigger('click')
    await flushPromises()
    expect(router.currentRoute.value.fullPath).toBe('/game/b')
  })
})

describe('Library in English', () => {
  it('shows its text and its tab in the current language', async () => {
    locale.value = 'en'
    try {
      register({ overrideComponent: vi.fn() } as any)
      expect(sections.find(s => s.id === 'library')!.label).toBe('Library')
      const { wrapper } = await home()
      expect(wrapper.text()).toContain('Your library is empty')
    } finally {
      locale.value = 'fr'
    }
  })
})
