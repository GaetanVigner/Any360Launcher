import { describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import AchievementList from '../components/AchievementList.vue'
import AppNavbar from '../components/AppNavbar.vue'
import ButtonGlyph from '../components/ButtonGlyph.vue'
import GameCapsule from '../components/GameCapsule.vue'
import GameCover from '../components/GameCover.vue'
import GameHero from '../components/GameHero.vue'
import GameShelf from '../components/GameShelf.vue'
import LibrarySidebar from '../components/LibrarySidebar.vue'
import OptionRow from '../components/OptionRow.vue'
import ReleaseBadge from '../components/ReleaseBadge.vue'
import UpdateTimeline from '../components/UpdateTimeline.vue'
import type { Game } from '../types'

const game = (over: Partial<Game> = {}): Game => ({ id: 'crackdown', title: 'Crackdown', state: 'installed', ...over })

describe('GameCapsule', () => {
  it('is one focusable button that opens its game', async () => {
    const wrapper = mount(GameCapsule, { props: { game: game() } })
    await wrapper.get('button[data-nav]').trigger('click')
    expect(wrapper.emitted('open')![0]).toEqual([game()])
  })

  it('uses hover-3d (cover + eight hover zones) on desktop, and none in Big Picture', () => {
    const desktop = mount(GameCapsule, { props: { game: game() } })
    expect(desktop.get('.hover-3d').element.children).toHaveLength(9)
    expect(mount(GameCapsule, { props: { game: game(), hover3d: false } }).find('.hover-3d').exists()).toBe(false)
  })

  it('in TV mode lights the focused card on :focus (controller focus), without hover-3d', () => {
    const tv = mount(GameCapsule, { props: { game: game(), hover3d: false, tv: true } })
    const card = tv.get('.aspect-\\[2\\/3\\]')
    for (const cls of ['group-focus:ring-4', 'motion-safe:group-focus:scale-110', 'group-focus:opacity-100']) {
      expect(card.classes()).toContain(cls)
    }
    expect(tv.get('button').attributes('data-game-id')).toBe('crackdown')
    expect(mount(GameCapsule, { props: { game: game() } }).get('.aspect-\\[2\\/3\\]').classes()).not.toContain('group-focus:ring-4')
  })

  it('shows playtime only when a module provides it', () => {
    expect(mount(GameCapsule, { props: { game: game() } }).findAll('p')).toHaveLength(1)
    expect(mount(GameCapsule, { props: { game: game({ playtimeMinutes: 0 }) } }).text()).toContain('Jamais lancé')
    expect(mount(GameCapsule, { props: { game: game({ playtimeMinutes: 90 }) } }).text().replace(/\s/g, ' ')).toContain('1,5 h')
  })

  it.each([
    ['update-available', 'Mise à jour'],
    ['running', 'En cours'],
    ['not-installed', 'Non installé'],
  ] as const)('labels the %s state', (state, label) => {
    expect(mount(GameCapsule, { props: { game: game({ state }) } }).text()).toContain(label)
  })

  it('badges a catalog port with its release state, a game without one with nothing', () => {
    const beta = mount(GameCapsule, { props: { game: game({ releaseState: 'beta' }) } }).get('[data-release-state]')
    expect(beta.text()).toBe('Bêta')
    expect(beta.classes()).toEqual(expect.arrayContaining(['badge-outline', 'badge-info', 'badge-xs']))
    expect(mount(GameCapsule, { props: { game: game() } }).find('[data-release-state]').exists()).toBe(false)
  })
})

describe('ReleaseBadge', () => {
  it.each([
    ['alpha', 'Alpha', 'badge-warning'],
    ['beta', 'Bêta', 'badge-info'],
    ['release', 'Version finale', 'badge-success'],
  ] as const)('shows %s as an outlined badge', (state, label, kind) => {
    const badge = mount(ReleaseBadge, { props: { state } }).get('span')
    expect(badge.text()).toBe(label)
    expect(badge.classes()).toEqual(expect.arrayContaining(['badge', 'badge-outline', 'badge-sm', kind]))
    expect(badge.attributes('title')).toBe('Avancement du portage')
  })

  it('shows nothing without a state or with one it does not know', () => {
    for (const state of [undefined, null, '', 'gold']) {
      expect(mount(ReleaseBadge, { props: { state } }).find('span').exists()).toBe(false)
    }
  })
})

describe('GameShelf', () => {
  it('passes TV mode to its capsules and turns hover-3d off', () => {
    const tv = mount(GameShelf, { props: { title: 'Bibliothèque', games: [game()], size: 'lg', tv: true } })
    expect(tv.findComponent(GameCapsule).props()).toMatchObject({ tv: true, hover3d: false })
    const desktop = mount(GameShelf, { props: { title: 'Récents', games: [game()] } })
    expect(desktop.findComponent(GameCapsule).props()).toMatchObject({ tv: false, hover3d: true })
  })
})

describe('GameCover', () => {
  it('shows the real artwork when there is one, lazily', () => {
    const img = mount(GameCover, { props: { id: 'a', title: 'A', src: '/art/a.png' } }).get('img')
    expect(img.attributes('src')).toBe('/art/a.png')
    expect(img.attributes('loading')).toBe('lazy')
  })

  it('generates a cover with the title wrapped over lines otherwise', () => {
    const svg = mount(GameCover, { props: { id: 'cod', title: 'Call of Duty: Black Ops' } }).get('svg')
    expect(svg.attributes('aria-label')).toBe('Call of Duty: Black Ops')
    expect(svg.findAll('tspan').map(t => t.text())).toEqual(['Call of Duty:', 'Black Ops'])
  })

  it("puts the game's own icon from the disc in the generated cover, never over real artwork", () => {
    const generated = mount(GameCover, { props: { id: 'a', title: 'A', icon: '/api/launcher/asset?id=a&path=icons%2Ftitle.png' } })
    expect(generated.get('[data-testid="cover-icon"]').attributes('href')).toBe('/api/launcher/asset?id=a&path=icons%2Ftitle.png')
    const real = mount(GameCover, { props: { id: 'a', title: 'A', src: '/art/a.png', icon: '/i.png' } })
    expect(real.find('[data-testid="cover-icon"]').exists()).toBe(false)
    expect(mount(GameCover, { props: { id: 'a', title: 'A' } }).find('[data-testid="cover-icon"]').exists()).toBe(false)
  })

  it('draws no title on a hero, the page heading carries it', () => {
    expect(mount(GameCover, { props: { id: 'a', title: 'A', variant: 'hero' } }).find('text').exists()).toBe(false)
  })
})

describe('GameHero', () => {
  it('offers Jouer for an installed game and emits play and settings', async () => {
    const wrapper = mount(GameHero, { props: { game: game() } })
    await wrapper.findAll('button').find(b => b.text().includes('Jouer'))!.trigger('click')
    await wrapper.get('button[aria-label="Réglages du jeu"]').trigger('click')
    expect(wrapper.emitted('play')).toHaveLength(1)
    expect(wrapper.emitted('settings')).toHaveLength(1)
  })

  it('offers to activate a game that needs its disc, unless an activation runs', async () => {
    const hero = mount(GameHero, { props: { game: game({ state: 'needs-disc' }) } })
    const button = hero.findAll('button').find(b => b.text().includes('Activer avec le disque'))!
    expect(hero.text()).not.toContain('Jouer')
    await button.trigger('click')
    expect(hero.emitted('activate')).toHaveLength(1)
    const busy = mount(GameHero, { props: { game: game({ state: 'needs-disc' }), busy: true } })
    expect(busy.findAll('button').find(b => b.text().includes('Activer'))!.attributes('disabled')).toBeDefined()
  })

  it('never shows an Installer or Mettre à jour that nothing handles', () => {
    const missing = mount(GameHero, { props: { game: game({ state: 'not-installed' }) } })
    expect(missing.text()).not.toContain('Installer')
    expect(missing.findAll('button').find(b => b.text().includes('Non installé'))!.attributes('disabled')).toBeDefined()
    const update = mount(GameHero, { props: { game: game({ state: 'update-available' }) } })
    expect(update.text()).not.toContain('Mettre à jour')
    expect(update.findAll('button').find(b => b.text().includes('Jouer'))!.attributes('disabled')).toBeUndefined()
  })

  it('offers Installer / Mettre à jour, and disables Jouer while running', () => {
    const onInstall = vi.fn()
    const onUpdate = vi.fn()
    const install = mount(GameHero, { props: { game: game({ state: 'not-installed' }), onInstall } })
    install.findAll('button').find(b => b.text().includes('Installer'))!.trigger('click')
    expect(onInstall).toHaveBeenCalledOnce()
    const update = mount(GameHero, { props: { game: game({ state: 'update-available' }), onUpdate } })
    update.findAll('button').find(b => b.text().includes('Mettre à jour'))!.trigger('click')
    expect(onUpdate).toHaveBeenCalledOnce()
    const running = mount(GameHero, { props: { game: game({ state: 'running' }) } })
    expect(running.findAll('button').find(b => b.text().includes('En cours'))!.attributes('disabled')).toBeDefined()
  })

  it('shows stats only for fields modules provided', () => {
    expect(mount(GameHero, { props: { game: game() } }).find('.stat').exists()).toBe(false)
    const full = mount(GameHero, { props: { game: game({ playtimeMinutes: 30, achievements: { unlocked: 3, total: 10 } }) } })
    expect(full.findAll('.stat')).toHaveLength(2)
    expect(full.text()).toContain('3/10')
  })
})

describe('LibrarySidebar', () => {
  const games = [game(), game({ id: 'tdu', title: 'Test Drive Unlimited', favorite: true })]

  it('filters by name, case-insensitively', () => {
    const names = mount(LibrarySidebar, { props: { games, query: 'TEST' } }).findAll('li button').map(b => b.text())
    expect(names.length).toBeGreaterThan(0)
    expect(names.every(n => n.includes('Test Drive'))).toBe(true)
  })

  it('groups favourites first and says when nothing matches', () => {
    expect(mount(LibrarySidebar, { props: { games } }).findAll('.menu-title').map(t => t.text()))
      .toEqual(['Favoris (1)', 'Tous les jeux (2)'])
    expect(mount(LibrarySidebar, { props: { games, query: 'zzz' } }).text()).toContain('Aucun jeu ne correspond')
  })

  it('with no game at all says so, without quoting an empty search', () => {
    const text = mount(LibrarySidebar, { props: { games: [] } }).text()
    expect(text).toContain('Aucun jeu pour l’instant.')
    expect(text).not.toContain('« »')
  })

  it('emits select and marks the selected game', async () => {
    const wrapper = mount(LibrarySidebar, { props: { games, selectedId: 'crackdown' } })
    expect(wrapper.get('.menu-active').text()).toContain('Crackdown')
    await wrapper.findAll('li button')[0]!.trigger('click')
    expect(wrapper.emitted('select')).toHaveLength(1)
  })
})

describe('OptionRow', () => {
  it('in the global scope shows its control and no Global/Personnalisé marker', () => {
    const wrapper = mount(OptionRow, { props: { label: 'FPS' }, slots: { default: '<input id="c" />' } })
    expect(wrapper.find('#c').exists()).toBe(true)
    expect(wrapper.text()).not.toMatch(/Global|Personnalisé/)
  })

  it('in a game scope says Global, or Personnalisé with a reset that emits', async () => {
    expect(mount(OptionRow, { props: { label: 'FPS', scope: 'game' } }).text()).toContain('Global')
    const wrapper = mount(OptionRow, { props: { label: 'FPS', scope: 'game', overridden: true } })
    expect(wrapper.text()).toContain('Personnalisé')
    await wrapper.get('button[aria-label="Revenir au réglage global"]').trigger('click')
    expect(wrapper.emitted('reset')).toHaveLength(1)
  })
})

describe('AppNavbar', () => {
  it('without sections shows just the wordmark and the options gear', async () => {
    const bare = mount(AppNavbar)
    expect(bare.find('[role="tablist"]').exists()).toBe(false)
    await bare.get('button[aria-label="Options"]').trigger('click')
    expect(bare.emitted('options')).toHaveLength(1)
  })

  it('shows module sections and actions', async () => {
    const full = mount(AppNavbar, {
      props: { sections: [{ id: 'library', label: 'Bibliothèque' }], active: 'library' },
      slots: { default: '<button id="action">BP</button>' },
    })
    expect(full.get('.tab-active').text()).toBe('Bibliothèque')
    expect(full.find('#action').exists()).toBe(true)
    await full.get('.tab').trigger('click')
    expect(full.emitted('navigate')![0]).toEqual(['library'])
  })
})

describe('UpdateTimeline', () => {
  it('lists releases and marks the installed one', () => {
    const wrapper = mount(UpdateTimeline, {
      props: {
        releases: [
          { version: 'v2', date: 'd', title: 't', notes: ['n'], current: true, url: 'https://x' },
          { version: 'v1', date: 'd', title: 't', notes: [] },
        ],
      },
    })
    expect(wrapper.findAll('.badge')).toHaveLength(1)
    expect(wrapper.text()).toContain('Installée')
    expect(wrapper.findAll('a')).toHaveLength(1)
  })
})

describe('AchievementList', () => {
  const achievements = [
    { id: 'l', name: 'Locked', description: 'd', progress: 0.5 },
    { id: 's', name: 'Secret name', description: 'spoiler', hidden: true },
    { id: 'u', name: 'Unlocked', description: 'd', unlockedAt: 'hier' },
  ]

  it('lists unlocked achievements first, shows progress, hides secret ones', () => {
    const wrapper = mount(AchievementList, { props: { achievements } })
    expect(wrapper.findAll('.list-row')[0]!.text()).toContain('Unlocked')
    expect(wrapper.findAll('progress')).toHaveLength(1)
    expect(wrapper.text()).toContain('Succès secret')
    expect(wrapper.text()).not.toContain('spoiler')
  })

  it('shows each icon, greyed while locked, never a secret one, and the gamerscore', () => {
    const wrapper = mount(AchievementList, {
      props: {
        achievements: [
          { id: 'u', name: 'U', description: 'd', unlockedAt: 'hier', icon: '/u.png', gamerscore: 20 },
          { id: 'l', name: 'L', description: 'd', icon: '/l.png', gamerscore: 10 },
          { id: 's', name: 'S', description: 'd', hidden: true, icon: '/s.png' },
        ],
      },
    })
    const images = wrapper.findAll('img')
    expect(images.map(i => i.attributes('src'))).toEqual(['/u.png', '/l.png'])
    expect(images[1]!.classes()).toContain('grayscale')
    expect(images[0]!.classes()).not.toContain('grayscale')
    expect(wrapper.text()).toContain('20 G')
  })

  it('honours a limit', () => {
    expect(mount(AchievementList, { props: { achievements, limit: 2 } }).findAll('.list-row')).toHaveLength(2)
  })
})

describe('ButtonGlyph', () => {
  it('draws face buttons round and others as keys', () => {
    expect(mount(ButtonGlyph, { props: { button: 'A' } }).classes()).toContain('rounded-full')
    expect(mount(ButtonGlyph, { props: { button: 'Start' } }).classes()).toContain('kbd')
  })
})
