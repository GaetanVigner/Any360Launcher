import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { locale } from '@any360/ui'
import { flushPromises, mount } from '@vue/test-utils'
import { connectShell } from '@any360/launcher'
import ControlsEditor from './ControlsEditor.vue'
import register from './index'
import ControlsOptions from './ControlsOptions.vue'
import { ANCHORS } from './anchors'
import { glyphUrl } from './glyphs'
import {
  duplicates, identity, POSITIONS, readLayouts, TARGETS, valid, writeLayouts, type Layouts,
} from './layout'
import { confirmPosition, familyOf, heldPositions, readPads } from './pads'
import { defaultKeyboard, KEY_TARGETS, keyDuplicates, keyName, mouseName, readKeyboard, writeKeyboard } from './keyboard'

// --- A fake Gamepad API ----------------------------------------------------------------------------------------------

function gamepad(index: number, id: string, held: number[] = [], axes = [0, 0, 0, 0]): Gamepad {
  return {
    index, id, connected: true, mapping: 'standard', axes, timestamp: 0, vibrationActuator: null, hapticActuators: [],
    buttons: Array.from({ length: 17 }, (_, i) => ({ pressed: held.includes(i), touched: held.includes(i), value: held.includes(i) ? 1 : 0 })),
  } as unknown as Gamepad
}

let connected: Gamepad[] = []
const XBOX = 'Xbox 360 Controller (XInput STANDARD GAMEPAD)'
const DUALSENSE = 'DualSense Wireless Controller (STANDARD GAMEPAD Vendor: 054c Product: 0ce6)'

/** Runs the page's poll once, as a frame would. */
let frames: FrameRequestCallback[] = []
function frame() {
  const pending = frames
  frames = []
  pending.forEach(f => f(performance.now()))
}

/** Options backend: GET returns `options`, PUT records. */
function backend(options: { global: Record<string, string>; overrides?: Record<string, string> }) {
  const puts: unknown[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (init?.method && init.method !== 'GET') {
      const body = JSON.parse(init.body as string)
      puts.push(body)
      if (body.value === null) delete options.global[body.key]
      else options.global[body.key] = body.value
      return new Response('{}')
    }
    return new Response(JSON.stringify({ global: options.global, overrides: options.overrides ?? {}, arguments: [] }))
  }))
  return puts
}

beforeEach(() => {
  connected = []
  frames = []
  connectShell({ openOptions: () => {}, notify: () => {} })
  vi.stubGlobal('requestAnimationFrame', (f: FrameRequestCallback) => (frames.push(f), frames.length))
  vi.stubGlobal('cancelAnimationFrame', () => {})
  vi.stubGlobal('ResizeObserver', class { observe() {} disconnect() {} })
  Object.defineProperty(navigator, 'getGamepads', { value: () => connected, configurable: true })
})
afterEach(() => vi.unstubAllGlobals())

// --- The model -------------------------------------------------------------------------------------------------------

describe('layouts', () => {
  it('has the sixteen controls of the 360 pad, each on its own button by default, and a place on the drawing', () => {
    expect(TARGETS).toHaveLength(16)
    expect(new Set(TARGETS.map(t => t.own)).size).toBe(16)
    expect([...POSITIONS].sort()).toEqual(TARGETS.map(t => t.own).sort())
    expect(duplicates(identity()).size).toBe(0)
    for (const t of TARGETS) expect(ANCHORS[t.id]).toBeDefined()
  })

  it('finds the controls that share a button', () => {
    const layout = { ...identity(), a: 'east' as const }
    expect([...duplicates(layout)].sort()).toEqual(['a', 'b'])
    expect(valid({ shared: layout, players: [null, null, null, null], keyboard: null })).toBe(false)
    expect(valid({ shared: { ...layout, b: 'south' }, players: [null, null, null, null], keyboard: null })).toBe(true)
  })

  it('writes Any360\'s bindings file: the shared swap and a player\'s own layout over it', () => {
    const layouts: Layouts = {
      shared: { ...identity(), a: 'east', b: 'south' },
      players: [null, { ...identity(), a: 'east', b: 'west', x: 'south' }, null, null],
      keyboard: null,
    }
    // The same document Any360's sys_object_tests reads through XamInputGetState (players 1 and 2).
    expect(JSON.parse(writeLayouts(layouts)!)).toEqual({
      version: 1,
      profiles: {
        gamepad: { 'xbox:a': ['east'], 'xbox:b': ['south'] },
        player2: { 'xbox:b': ['west'], 'xbox:x': ['south'], base: 'gamepad' },
      },
    })
    expect(readLayouts(writeLayouts(layouts))).toEqual(layouts)
  })

  it('passes nothing when every control is on its own button, and keeps what the page does not edit', () => {
    expect(writeLayouts({ shared: identity(), players: [null, null, null, null], keyboard: null })).toBeNull()
    expect(writeLayouts({ shared: identity(), players: [identity(), null, null, null], keyboard: null })).toBeNull() // same as shared
    const previous = JSON.stringify({ version: 1, profiles: { gamepad: { 'xbox:a': ['east'], 'xbox:right_y': [{ control: 'right_y', invert: true }] }, keyboard_mouse: { 'xbox:a': ['key:space'] } } })
    const next = JSON.parse(writeLayouts({ shared: identity(), players: [null, null, null, null], keyboard: null }, previous)!)
    expect(next.profiles).toEqual({ gamepad: { 'xbox:right_y': [{ control: 'right_y', invert: true }] }, keyboard_mouse: { 'xbox:a': ['key:space'] } })
  })

  it('reads an empty, broken or other-version value as the default layout', () => {
    for (const value of [null, '', '{oops', '{"version":2,"profiles":{}}']) {
      expect(readLayouts(value)).toEqual({ shared: identity(), players: [null, null, null, null], keyboard: null })
    }
  })
})

// --- Pads -----------------------------------------------------------------------------------------------------------

describe('pads', () => {
  it('knows the pad family from the browser\'s id', () => {
    expect(familyOf(XBOX)).toBe('xbox360')
    expect(familyOf(DUALSENSE)).toBe('ps5')
    expect(familyOf('Wireless Controller (STANDARD GAMEPAD Vendor: 054c Product: 09cc)')).toBe('ps4')
    expect(familyOf('054c-0268-PLAYSTATION(R)3 Controller')).toBe('ps3')
    expect(familyOf('Pro Controller (STANDARD GAMEPAD Vendor: 057e Product: 2009)')).toBe('switch')
    expect(familyOf('Steam Deck (Vendor: 28de Product: 1205)')).toBe('steam_deck')
    expect(familyOf('Xbox Wireless Controller (STANDARD GAMEPAD Vendor: 045e Product: 0b13)')).toBe('xbox_one')
    expect(familyOf('Some pad')).toBe('xbox360')
  })

  it('confirms with A on Xbox, cross on PlayStation and A (east) on Switch', () => {
    expect(confirmPosition('xbox360')).toBe('south')
    expect(confirmPosition('ps5')).toBe('south')
    expect(confirmPosition('switch')).toBe('east')
  })

  it('numbers players in the browser\'s order and reads buttons by position, triggers past half', () => {
    connected = [gamepad(2, DUALSENSE), gamepad(0, XBOX, [0, 7])]
    const pads = readPads()
    expect(pads.map(p => [p.pad.player, p.pad.family])).toEqual([[0, 'xbox360'], [1, 'ps5']])
    expect([...heldPositions(pads[0]!.raw)]).toEqual(['south', 'right_trigger'])
  })

  it('has every pad family\'s image of every button the page shows', () => {
    for (const family of ['xbox360', 'xbox_one', 'ps3', 'ps4', 'ps5', 'switch', 'steam_controller', 'steam_deck'] as const) {
      for (const position of POSITIONS) expect(glyphUrl(family, position), `${family} ${position}`).toMatch(/^data:image\/svg\+xml/)
    }
  })
})

// --- The page --------------------------------------------------------------------------------------------------------

describe('Controls module', () => {
  it('fills Options › Contrôles and adds the full-screen page for Big Picture', () => {
    const host = { registerExtension: vi.fn(), addRoute: vi.fn() }
    register(host as never)
    expect(host.registerExtension).toHaveBeenCalledWith('launcher.options.controls', ControlsOptions)
    expect(host.addRoute).toHaveBeenCalledWith(expect.objectContaining({ path: '/bigpicture/controls', meta: { fullscreen: true } }))
  })

  async function page(options = { global: {} as Record<string, string> }) {
    const puts = backend(options)
    const wrapper = mount(ControlsEditor, { attachTo: document.body })
    await flushPromises()
    return { wrapper, puts, entry: (id: string) => wrapper.find(`[data-target="${id}"]`) }
  }

  it('shows the sixteen controls, each with its button', async () => {
    const { wrapper } = await page()
    expect(wrapper.findAll('[data-target]')).toHaveLength(16)
    expect(wrapper.findAll('[data-bound]')).toHaveLength(16)
    expect(wrapper.find('[data-save]').attributes('disabled')).toBeDefined() // nothing changed
    wrapper.unmount()
  })

  it('swaps A and B with the mouse: red while both are on one button, saved once each has its own', async () => {
    const { wrapper, puts, entry } = await page()
    await entry('a').trigger('click')
    await wrapper.find('[data-position][aria-label="bouton de droite"]').trigger('click')
    expect(entry('a').classes()).toContain('border-error')
    expect(entry('b').classes()).toContain('border-error')
    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
    expect(wrapper.find('[data-save]').attributes('disabled')).toBeDefined()

    await entry('b').trigger('click')
    await wrapper.find('[data-position][aria-label="bouton du bas"]').trigger('click')
    expect(wrapper.find('.border-error').exists()).toBe(false)
    await wrapper.find('[data-save]').trigger('click')
    await flushPromises()
    expect(puts).toHaveLength(1)
    expect(JSON.parse((puts[0] as { value: string }).value).profiles.gamepad).toEqual({ 'xbox:a': ['east'], 'xbox:b': ['south'] })
    wrapper.unmount()
  })

  it('takes the button from the pad that chose: its confirm press is not taken, the next button is', async () => {
    const { wrapper, entry } = await page()
    connected = [gamepad(0, XBOX), gamepad(1, DUALSENSE)]
    frame()
    ;(entry('x').element as HTMLElement).focus()
    connected = [gamepad(0, XBOX, [0]), gamepad(1, DUALSENSE)] // A on pad 1: choose X
    frame()
    await flushPromises()
    expect(wrapper.find('[role="status"]').exists()).toBe(true)
    connected = [gamepad(0, XBOX, [0]), gamepad(1, DUALSENSE, [3])] // the other pad's triangle: not this choice's pad
    frame()
    connected = [gamepad(0, XBOX, [0, 4]), gamepad(1, DUALSENSE)] // still holding A, LB goes down: LB does X
    frame()
    await flushPromises()
    expect(wrapper.find('[role="status"]').exists()).toBe(false)
    expect(entry('x').attributes('aria-label')).toContain('bouton gauche (LB)')
    expect(entry('x').classes()).toContain('border-error') // LB does LB too
    wrapper.unmount()
  })

  it("opens on the player of the first pad used, LB / RB change player, and that player's pad rumbles", async () => {
    const { wrapper, puts, entry } = await page()
    const rumbles: number[] = []
    const withMotor = (pad: Gamepad) => Object.assign(pad, { vibrationActuator: { playEffect: async () => { rumbles.push(pad.index) } } })
    connected = [withMotor(gamepad(0, XBOX)), withMotor(gamepad(1, DUALSENSE))]
    frame()
    connected = [withMotor(gamepad(0, XBOX)), withMotor(gamepad(1, DUALSENSE, [], [0.9, 0, 0, 0]))] // player 2 pushes the stick
    frame()
    await flushPromises()
    const active = () => wrapper.find('[role="tab"][aria-selected="true"]').text()
    expect(active()).toContain('Joueur 2')
    expect(rumbles).toEqual([1])
    expect(wrapper.find('[data-light="2"]').attributes('stroke')).toBe('#ef4444') // player 2's light, red
    expect(wrapper.find('[data-scope]').text()).toContain('Joueur 2 (rouge)')

    // Player 1's pad goes on to player 3 with RB: the page stays there (no following back to player 1).
    connected = [withMotor(gamepad(0, XBOX)), withMotor(gamepad(1, DUALSENSE))]
    frame()
    connected = [withMotor(gamepad(0, XBOX, [5])), withMotor(gamepad(1, DUALSENSE))]
    frame()
    await flushPromises()
    expect(active()).toContain('Joueur 3')
    connected = [withMotor(gamepad(0, XBOX)), withMotor(gamepad(1, DUALSENSE))]
    frame()
    connected = [withMotor(gamepad(0, XBOX, [4])), withMotor(gamepad(1, DUALSENSE))] // LB: back to player 2
    frame()
    await flushPromises()
    expect(active()).toContain('Joueur 2')

    await entry('a').trigger('click')
    await wrapper.find('[data-position][aria-label="bouton de droite"]').trigger('click')
    await entry('b').trigger('click')
    await wrapper.find('[data-position][aria-label="bouton du bas"]').trigger('click')
    await wrapper.find('[data-save]').trigger('click')
    await flushPromises()
    expect(JSON.parse((puts[0] as { value: string }).value).profiles).toEqual({
      player2: { 'xbox:a': ['east'], 'xbox:b': ['south'], base: 'gamepad' },
    })
    wrapper.unmount()
  })

  it('in Big Picture: player cards with their number and colour, and a bar of what each button does', async () => {
    backend({ global: {} })
    const wrapper = mount(ControlsEditor, { props: { fullscreen: true }, attachTo: document.body })
    await flushPromises()
    const cards = wrapper.findAll('[data-players] [role="tab"]')
    expect(cards.map(c => c.text())).toEqual(['★TousCommune', '1Joueur 1Sans manette', '2Joueur 2Sans manette', '3Joueur 3Sans manette', '4Joueur 4Sans manette'])
    const hints = wrapper.findAll('[data-hints] button').map(b => b.text())
    expect(hints).toEqual(['Onglet', 'Choisir', 'Par défaut', 'Annuler', 'Retour', 'Valider'])
    await wrapper.findAll('[data-hints] button')[4]!.trigger('click')
    expect(wrapper.emitted('close')).toHaveLength(1)
    wrapper.unmount()
  })

  it('cancels a choice with Échap without changing anything', async () => {
    const { wrapper, entry } = await page()
    await entry('a').trigger('click')
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
    await flushPromises()
    expect(wrapper.find('[role="status"]').exists()).toBe(false)
    expect(wrapper.find('[data-save]').attributes('disabled')).toBeDefined()
    wrapper.unmount()
  })
})

// --- The keyboard and mouse ---------------------------------------------------------------------------------------

describe('keyboard and mouse', () => {
  it('has a complete default layout, every key once, every control placed on the drawing', () => {
    const keyboard = defaultKeyboard()
    expect(KEY_TARGETS).toHaveLength(24)
    expect(keyDuplicates(keyboard.layout).size).toBe(0)
    for (const t of KEY_TARGETS) {
      expect(keyboard.layout[t.id]).toMatch(/^(key|mouse):/)
      expect(ANCHORS[t.anchor]).toBeDefined()
      expect(glyphUrl('keyboard_mouse', keyboard.layout[t.id]), keyboard.layout[t.id]).toMatch(/^data:image/)
    }
  })

  it('writes the profile Any360 hands to the runtime: buttons, both sticks from keys, mouse look', () => {
    const keyboard = defaultKeyboard()
    const profile = writeKeyboard(keyboard)
    expect(profile['xbox:a']).toEqual(['key:space'])
    expect(profile['xbox:rt']).toEqual(['mouse:left'])
    expect(profile['xbox:left_y']).toEqual(['key:w', { control: 'key:s', value: -1 }])
    expect(profile['xbox:right_x']).toEqual(['key:right', { control: 'key:left', value: -1 }, { control: 'mouse:x', sensitivity: 1 }])
    expect(readKeyboard(profile)).toEqual(keyboard)
    const noMouse = { ...keyboard, mouseLook: false }
    expect(readKeyboard(writeKeyboard(noMouse))).toEqual(noMouse)
  })

  it('names keys by place (event.code) and the three mouse buttons the runtime reads', () => {
    expect(keyName({ code: 'KeyW' })).toBe('key:w')
    expect(keyName({ code: 'Digit4' })).toBe('key:4')
    expect(keyName({ code: 'Space' })).toBe('key:space')
    expect(keyName({ code: 'ShiftRight' })).toBe('key:shift')
    expect(keyName({ code: 'Numpad7' })).toBe('key:numpad_7')
    expect(keyName({ code: 'F11' })).toBe('key:f11')
    expect(keyName({ code: 'Escape' })).toBeNull() // reserved: it cancels a choice
    expect([0, 1, 2, 3].map(mouseName)).toEqual(['mouse:left', 'mouse:middle', 'mouse:right', null])
  })

  it("remaps a key and a mouse button, shows a key used twice in red, and saves the keyboard's player", async () => {
    const puts = backend({ global: {} })
    const wrapper = mount(ControlsEditor, { attachTo: document.body })
    await flushPromises()
    // Player 2's page: the keyboard joins them like a new pad, and their page shows it.
    await wrapper.findAll('[data-players] [role="tab"]')[2]!.trigger('click')
    expect(wrapper.find('[data-device]').exists()).toBe(false)
    await wrapper.find('[data-join-keyboard]').trigger('click')
    expect(wrapper.find('[data-device="keyboard"]').attributes('aria-checked')).toBe('true')
    expect(wrapper.findAll('[data-players] [role="tab"]')[2]!.text()).toContain('Clavier')
    const entry = (id: string) => wrapper.find(`[data-target="${id}"]`)
    expect(wrapper.findAll('[data-target]')).toHaveLength(24)
    expect(entry('a').attributes('aria-label')).toBe('A : space')

    await entry('a').trigger('click')
    window.dispatchEvent(new KeyboardEvent('keydown', { code: 'KeyJ', key: 'j' }))
    await flushPromises()
    expect(entry('a').attributes('aria-label')).toBe('A : J')

    await entry('lt').trigger('click')
    await wrapper.find('[data-mouse-zone]').trigger('mousedown', { button: 1 })
    expect(entry('lt').attributes('aria-label')).toBe('Gâchette G : clic molette')

    await entry('b').trigger('click')
    window.dispatchEvent(new KeyboardEvent('keydown', { code: 'KeyW', key: 'w' })) // W moves the left stick up
    await flushPromises()
    expect(entry('b').classes()).toContain('border-error')
    expect(entry('lstick_up').classes()).toContain('border-error')
    expect(wrapper.find('[data-save]').attributes('disabled')).toBeDefined()
    await entry('b').trigger('click')
    window.dispatchEvent(new KeyboardEvent('keydown', { code: 'KeyK', key: 'k' }))
    await flushPromises()

    expect(wrapper.find('[data-light="2"]').attributes('stroke')).toBe('#ef4444')
    // Their pad's layout is a click away.
    await wrapper.find('[data-device="pad"]').trigger('click')
    expect(wrapper.findAll('[data-target]')).toHaveLength(16)
    await wrapper.find('[data-save]').trigger('click')
    await flushPromises()
    const bindings = puts.find(p => (p as { key: string }).key === 'inputBindings') as { value: string }
    const profile = JSON.parse(bindings.value).profiles.keyboard_mouse
    expect(profile['xbox:a']).toEqual(['key:j'])
    expect(profile['xbox:b']).toEqual(['key:k'])
    expect(profile['xbox:lt']).toEqual(['mouse:middle'])
    expect(puts).toContainEqual({ game: null, key: 'keyboardPlayer', value: '2' })
    wrapper.unmount()
  })

  it('moves the keyboard from one player to another, or takes it away', async () => {
    const puts = backend({ global: { keyboardPlayer: '1' } })
    const wrapper = mount(ControlsEditor, { attachTo: document.body })
    await flushPromises()
    const tabs = () => wrapper.findAll('[data-players] [role="tab"]')
    expect(tabs()[1]!.text()).toContain('Clavier')
    await tabs()[3]!.trigger('click')
    expect(wrapper.find('[data-join-keyboard]').text()).toContain('pris au joueur 1')
    await wrapper.find('[data-join-keyboard]').trigger('click')
    expect(tabs()[1]!.text()).not.toContain('Clavier')
    expect(tabs()[3]!.text()).toContain('Clavier')
    await wrapper.find('[data-leave-keyboard]').trigger('click')
    expect(wrapper.find('[data-join-keyboard]').exists()).toBe(true)
    await wrapper.find('[data-save]').trigger('click')
    await flushPromises()
    expect(puts).toContainEqual({ game: null, key: 'keyboardPlayer', value: '0' })
    wrapper.unmount()
  })
})

describe('languages', () => {
  it('shows the page in English when the launcher is in English', async () => {
    backend({ global: {} })
    locale.value = 'en'
    try {
      const wrapper = mount(ControlsEditor, { attachTo: document.body })
      await flushPromises()
      expect(wrapper.find('[data-players]').text()).toContain('All players')
      expect(wrapper.find('[data-target="lt"]').attributes('aria-label')).toBe('Left trigger: left trigger')
      expect(wrapper.find('[data-save]').text()).toBe('Save')
      wrapper.unmount()
    } finally {
      locale.value = 'fr'
    }
  })
})
