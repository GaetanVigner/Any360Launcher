import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { locale } from '@any360/ui'
import AchievementsSection from './AchievementsSection.vue'
import register from './index'
import { toAchievements, type AchievementItem, type AchievementSummary } from './achievements'

afterEach(() => vi.unstubAllGlobals())

const item = (over: Partial<AchievementItem>): AchievementItem => ({
  id: 1, name: 'First', description: 'Do it', gamerscore: 20, secret: false, iconUrl: '/icon/1.png', unlockedAt: null, ...over,
})

const summary: AchievementSummary = {
  items: [
    item({ id: 1, unlockedAt: new Date(Date.now() - 86400_000).toISOString() }),
    item({ id: 2, name: 'Hidden', description: 'Secret achievement', secret: true, gamerscore: 30 }),
    item({ id: 3, name: 'Last', gamerscore: 50, iconUrl: null, unlockedAt: '' }),
  ],
  unlocked: 2, total: 3, gamerscore: 70, gamerscoreTotal: 100, unlocksFile: 'x',
}

function backend(answer: AchievementSummary) {
  const fetch = vi.fn(async () => new Response(JSON.stringify(answer)))
  vi.stubGlobal('fetch', fetch)
  return fetch
}

const game = { id: 'crack down', title: 'Crackdown', state: 'installed' as const }

describe('Achievements module', () => {
  it('adds the section to game pages, before the others', () => {
    const host = { registerExtension: vi.fn() }
    register(host as any)
    expect(host.registerExtension).toHaveBeenCalledWith('launcher.game-sections', AchievementsSection, 5)
  })
})

describe('toAchievements', () => {
  it('maps to the design system list, dates made relative', () => {
    const [first, hidden, last] = toAchievements(summary.items)
    expect(first).toMatchObject({ id: '1', icon: '/icon/1.png', gamerscore: 20, unlockedAt: 'hier' })
    expect(hidden).toMatchObject({ hidden: true, unlockedAt: undefined })
    expect(last).toMatchObject({ unlockedAt: 'Débloqué', icon: undefined }) // unlocked, date unknown
  })

  it('filters unlocked and locked ones', () => {
    expect(toAchievements(summary.items, 'unlocked').map(a => a.id)).toEqual(['1', '3'])
    expect(toAchievements(summary.items, 'locked').map(a => a.id)).toEqual(['2'])
  })
})

describe('AchievementsSection', () => {
  it('shows the count, the gamerscore and every achievement', async () => {
    const fetch = backend(summary)
    const wrapper = mount(AchievementsSection, { props: { game } })
    await flushPromises()
    expect(fetch).toHaveBeenCalledWith('/api/Achievements/list?id=crack%20down')
    expect(wrapper.text()).toContain('2 / 3')
    expect(wrapper.text()).toContain('70 / 100 G')
    expect(wrapper.findAll('.list-row')).toHaveLength(3)
    expect(wrapper.text()).toContain('Succès secret') // the locked secret one keeps its secret
    expect(wrapper.findAll('img')).toHaveLength(1)    // no icon shown for the secret one, none for the last
  })

  it('filters with the tabs', async () => {
    backend(summary)
    const wrapper = mount(AchievementsSection, { props: { game } })
    await flushPromises()
    await wrapper.findAll('[role="tab"]').find(t => t.text() === 'À obtenir')!.trigger('click')
    expect(wrapper.findAll('.list-row')).toHaveLength(1)
    await wrapper.findAll('[role="tab"]').find(t => t.text() === 'Débloqués')!.trigger('click')
    expect(wrapper.findAll('.list-row')).toHaveLength(2)
  })

  it('stays hidden for a game without achievements, or when the core is unreachable', async () => {
    backend({ items: [], unlocked: 0, total: 0, gamerscore: 0, gamerscoreTotal: 0 })
    const wrapper = mount(AchievementsSection, { props: { game } })
    await flushPromises()
    expect(wrapper.find('section').exists()).toBe(false)

    vi.stubGlobal('fetch', vi.fn(async () => { throw new TypeError('offline') }))
    const offline = mount(AchievementsSection, { props: { game } })
    await flushPromises()
    expect(offline.find('section').exists()).toBe(false)
  })

  it('appears once the game is activated, and reads new unlocks after a session', async () => {
    let answer: AchievementSummary = { items: [], unlocked: 0, total: 0, gamerscore: 0, gamerscoreTotal: 0 }
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify(answer))))
    const wrapper = mount(AchievementsSection, { props: { game: { ...game, state: 'needs-disc' as const } } })
    await flushPromises()
    expect(wrapper.find('section').exists()).toBe(false)

    answer = { ...summary, unlocked: 0 }
    await wrapper.setProps({ game: { ...game, achievements: { unlocked: 0, total: 3 } } })
    await flushPromises()
    expect(wrapper.text()).toContain('0 / 3')
    await wrapper.findAll('[role="tab"]').find(t => t.text() === 'À obtenir')!.trigger('click')

    answer = summary
    await wrapper.setProps({ game: { ...game, achievements: { unlocked: 2, total: 3 } } })
    await flushPromises()
    expect(wrapper.text()).toContain('2 / 3')
    expect(wrapper.findAll('.list-row')).toHaveLength(1) // same game: the chosen tab stays
  })

  it('speaks English when the launcher does', async () => {
    locale.value = 'en'
    try {
      backend(summary)
      const wrapper = mount(AchievementsSection, { props: { game } })
      await flushPromises()
      expect(wrapper.find('h2').text()).toBe('Achievements')
      expect(wrapper.findAll('[role="tab"]').map(t => t.text())).toEqual(['All', 'Unlocked', 'Locked'])
      expect(toAchievements(summary.items)[0]!.unlockedAt).toBe('yesterday')
    } finally {
      locale.value = 'fr'
    }
  })
})
