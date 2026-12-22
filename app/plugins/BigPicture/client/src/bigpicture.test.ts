import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory, createRouter } from 'vue-router'
import { connectShell, games, registerSection } from '@any360/launcher'
import { locale } from '@any360/ui'
import BigPictureView from './BigPictureView.vue'

// jsdom: no layout, no Gamepad API, no CSS.escape.
beforeEach(() => {
  vi.stubGlobal('CSS', { escape: (s: string) => s })
  Element.prototype.scrollIntoView = vi.fn()
  games.value = [
    { id: 'a', title: 'Alpha', state: 'installed' },
    { id: 'b', title: 'Bravo', state: 'installed', lastPlayed: 'hier' },
    { id: 'c', title: 'Charlie', state: 'not-installed' },
  ]
})
afterEach(() => {
  vi.unstubAllGlobals()
  document.body.innerHTML = ''
})

async function screen(path = '/bigpicture') {
  const openOptions = vi.fn()
  connectShell({ openOptions, notify: () => {} })
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<div/>' } },
      { path: '/bigpicture', component: BigPictureView },
      { path: '/bigpicture/store', component: { template: '<div/>' } },
    ],
  })
  await router.push(path)
  const wrapper = mount(BigPictureView, { global: { plugins: [router] }, attachTo: document.body })
  await flushPromises()
  return { wrapper, router, openOptions }
}

const active = () => document.activeElement as HTMLElement
const card = (wrapper: Awaited<ReturnType<typeof screen>>['wrapper'], id: string) =>
  wrapper.findAll(`[data-game-id="${id}"]`)[0]!

describe('Big Picture', () => {
  it('starts on a game card, the last one played, and shows it in the hero', async () => {
    const { wrapper } = await screen()
    expect(active().dataset.gameId).toBe('b')
    expect(active().closest('[data-shelf]')).not.toBeNull()
    expect(wrapper.get('h1').text()).toBe('Bravo')
    expect(document.documentElement.classList).toContain('any360-tv')
    wrapper.unmount()
    expect(document.documentElement.classList).not.toContain('any360-tv')
  })

  it('focuses the start card when the game list arrives after the screen', async () => {
    games.value = []
    const { wrapper } = await screen()
    expect(active().dataset.gameId).toBeUndefined()
    games.value = [{ id: 'z', title: 'Zulu', state: 'installed' }]
    await flushPromises()
    expect(active().dataset.gameId).toBe('z')
    wrapper.unmount()
  })

  it('a first arrow press with nothing focused goes to the selected card, not the header', async () => {
    const { wrapper } = await screen()
    active().blur()
    for (const el of wrapper.findAll('[data-nav]')) {
      Object.defineProperty(el.element, 'offsetParent', { get: () => document.body })
    }
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }))
    expect(active().dataset.gameId).toBe('b')
    wrapper.unmount()
  })

  it('shows lit TV cards in both shelves', async () => {
    const { wrapper } = await screen()
    expect(wrapper.findAll('[data-game-id]')).toHaveLength(4) // Reprendre (1) + Bibliothèque (3)
    expect(card(wrapper, 'a').find('.aspect-\\[2\\/3\\]').classes()).toContain('group-focus:ring-4')
    wrapper.unmount()
  })

  it('moving onto a card selects its game in the hero', async () => {
    const { wrapper } = await screen()
    ;(card(wrapper, 'a').element as HTMLElement).focus()
    await flushPromises()
    expect(wrapper.get('h1').text()).toBe('Alpha')
    wrapper.unmount()
  })

  it('A on a card brings focus to Jouer for that game', async () => {
    const { wrapper } = await screen()
    await card(wrapper, 'a').trigger('click')
    await flushPromises()
    expect(active().textContent).toContain('Jouer')
    expect(wrapper.get('h1').text()).toBe('Alpha')
    wrapper.unmount()
  })

  it('opens the launcher settings and the selected game settings', async () => {
    const { wrapper, openOptions } = await screen()
    await wrapper.findAll('button').find(b => b.text() === 'Réglages')!.trigger('click')
    await wrapper.findAll('button').find(b => b.text().includes('Réglages du jeu'))!.trigger('click')
    expect(openOptions.mock.calls[0]![0]).toBeUndefined() // global settings
    expect(openOptions.mock.calls[1]![0]).toMatchObject({ id: 'b' })
    wrapper.unmount()
  })

  it('Jouer is disabled for a game that is not installed', async () => {
    const { wrapper } = await screen()
    await card(wrapper, 'c').trigger('click')
    await flushPromises()
    expect(wrapper.findAll('button').find(b => b.text().includes('Jouer'))!.attributes('disabled')).toBeDefined()
    wrapper.unmount()
  })

  it('B / Escape never leaves Big Picture: it goes back to the selected card', async () => {
    const { wrapper, router } = await screen()
    await card(wrapper, 'a').trigger('click')
    await flushPromises()
    expect(active().dataset.gameId).toBeUndefined() // on Jouer
    for (let i = 0; i < 3; i++) {
      window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
      await flushPromises()
      expect(active().dataset.gameId).toBe('a')
      expect(router.currentRoute.value.path).toBe('/bigpicture')
    }
    wrapper.unmount()
  })

  it('the menu leaves Big Picture, B only closes the menu', async () => {
    const { wrapper, router, openOptions } = await screen()
    const menu = wrapper.get('[data-menu]').element as HTMLDialogElement
    menu.showModal = () => menu.setAttribute('open', '')
    menu.close = () => menu.removeAttribute('open')
    const button = wrapper.get('[data-menu-button]')

    await button.trigger('click')
    expect(menu.hasAttribute('open')).toBe(true)
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
    await flushPromises()
    expect(menu.hasAttribute('open')).toBe(false)
    expect(router.currentRoute.value.path).toBe('/bigpicture')

    await button.trigger('click')
    await wrapper.findAll('[data-menu] button').find(b => b.text() === 'Réglages')!.trigger('click')
    expect(menu.hasAttribute('open')).toBe(false)
    expect(openOptions).toHaveBeenCalledOnce()

    await button.trigger('click')
    await wrapper.get('[data-quit]').trigger('click')
    await flushPromises()
    expect(router.currentRoute.value.path).toBe('/')
    wrapper.unmount()
  })

  it('up / down / left / right reach everything, line by line, and go back the way they came', async () => {
    const { wrapper } = await screen()
    for (const el of document.querySelectorAll<HTMLElement>('body *')) {
      Object.defineProperty(el, 'offsetParent', { configurable: true, get: () => document.body })
    }
    const go = async (...keys: string[]) => {
      for (const key of keys) window.dispatchEvent(new KeyboardEvent('keydown', { key: `Arrow${key}` }))
      await flushPromises()
    }
    expect(active().dataset.gameId).toBe('b') // Reprendre
    await go('Down', 'Right')
    const middle = active()
    expect(middle.dataset.gameId).toBe('b') // Bibliothèque: a, then b
    await go('Right', 'Left')
    expect(active()).toBe(middle)
    await go('Up', 'Down')
    expect(active()).toBe(middle)
    await go('Up', 'Up')
    expect(active().textContent).toContain('Jouer')
    await go('Up')
    expect(active().closest('header')).not.toBeNull()
    await go('Up')
    expect(active().closest('header')).not.toBeNull()
    wrapper.unmount()
  })

  it('comes back to the settings a page was opened from', async () => {
    const { wrapper, openOptions } = await screen('/bigpicture?settings=controls&game=a')
    expect(openOptions).toHaveBeenCalledWith(expect.objectContaining({ id: 'a' }), 'controls')
    wrapper.unmount()
  })

  it('speaks English when the launcher does', async () => {
    locale.value = 'en'
    try {
      const { wrapper } = await screen()
      expect(wrapper.findAll('button').some(b => b.text().includes('Play'))).toBe(true)
      expect(wrapper.text()).toContain('Game settings')
      wrapper.unmount()
    } finally {
      locale.value = 'fr'
    }
  })

  it("opens the modules' Big Picture screens (the store) from its header, and selects a game sent back", async () => {
    registerSection({ id: 'store', label: 'Magasin', to: '/store', tv: '/bigpicture/store', order: 10 })
    registerSection({ id: 'desk-only', label: 'Desk', to: '/desk' })
    const { wrapper, router } = await screen()
    const buttons = wrapper.findAll('[data-section]')
    expect(buttons.map(b => b.text())).toEqual(['Magasin'])
    await buttons[0]!.trigger('click')
    await flushPromises()
    expect(router.currentRoute.value.path).toBe('/bigpicture/store')
    wrapper.unmount()

    // The store's Play: back to Big Picture with that game in the hero.
    const back = await screen('/bigpicture?game=c')
    expect(back.wrapper.get('h1').text()).toBe('Charlie')
    back.wrapper.unmount()
  })
})
