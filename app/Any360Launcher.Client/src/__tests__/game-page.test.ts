import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import GamePage from '../views/GamePage.vue'
import * as launcher from '../launcher'

beforeEach(() => {
  launcher.status.loading = false
  // No job for any game: the page's activation follow-up ends at once.
  vi.stubGlobal('fetch', vi.fn(async () => new Response('[]')))
})
afterEach(() => vi.unstubAllGlobals())

const page = async (game: Parameters<typeof launcher.launch>[0]) => {
  launcher.games.value = [game]
  const wrapper = mount(GamePage, { props: { id: game.id } })
  await flushPromises()
  return wrapper
}

describe('GamePage', () => {
  it('says why a game cannot start, with no button that does nothing', async () => {
    const wrapper = await page({ id: 'crackdown', title: 'Crackdown', state: 'not-installed', missingExecutable: '/games/crackdown/build/crackdown' })
    expect(wrapper.get('[data-missing]').text()).toContain('/games/crackdown/build/crackdown')
    expect(wrapper.text()).not.toContain('Installer')
    expect(wrapper.findAll('button').find(b => b.text().includes('Non installé'))!.attributes('disabled')).toBeDefined()
  })

  it('says when a game has no version for this system', async () => {
    const wrapper = await page({ id: 'x', title: 'X', state: 'not-installed', missingExecutable: '' })
    expect(wrapper.get('[data-missing]').text()).toContain('pas de version pour ce système')
  })

  it('offers the disc activation for a game that needs it, and nothing more for an installed one', async () => {
    const needs = await page({ id: 'tdu', title: 'TDU', state: 'needs-disc' })
    expect(needs.find('[data-activation]').exists()).toBe(true)
    const installed = await page({ id: 'tdu', title: 'TDU', state: 'installed' })
    expect(installed.find('[data-activation]').exists()).toBe(false)
    expect(installed.find('[data-missing]').exists()).toBe(false)
    expect(installed.text()).toContain('Jouer')
  })
})
