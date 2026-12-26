import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory, createRouter } from 'vue-router'
import OptionsDialog from '../components/OptionsDialog.vue'

// The options window's Vidéo rows: Any360's frame counter (fpsOverlay, passed as --any360_fps_overlay=true by the core)
// and FSR 1 upscaling (fsr / fsrSharpness, passed as --any360_upscale=fsr1 / --any360_fsr_sharpness by the core).
let global: Record<string, string>
let overrides: Record<string, string>
let posted: { game: string | null; key: string; value: string | null }[]
let features: string[] | null

beforeEach(() => {
  global = { fpsOverlay: 'false', vsync: 'true', fsr: 'false' }
  overrides = {}
  posted = []
  features = null
  if (!HTMLDialogElement.prototype.showModal) HTMLDialogElement.prototype.showModal = function () {}
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (init?.method === 'POST') {
      const change = JSON.parse(String(init.body))
      posted.push(change)
      const target = change.game ? overrides : global
      if (change.value === null) delete target[change.key]
      else target[change.key] = change.value
      return new Response('{}')
    }
    expect(url).toContain('/api/launcher/options')
    const game = url.includes('?game=')
    return new Response(JSON.stringify({ global, overrides: game ? overrides : {}, arguments: [], features: game ? features : null }))
  }))
})
afterEach(() => vi.unstubAllGlobals())

describe('OptionsDialog', () => {
  it('switches the frame counter on and off as the fpsOverlay option', async () => {
    const wrapper = mount(OptionsDialog, { props: { open: false } })
    await wrapper.setProps({ open: true })
    await flushPromises()
    const toggle = wrapper.get<HTMLInputElement>('input[aria-label="Compteur d’images par seconde"]')
    expect(toggle.element.checked).toBe(false)  // off by default
    await toggle.setValue(true)
    await flushPromises()
    expect(posted).toEqual([{ game: null, key: 'fpsOverlay', value: 'true' }])
    expect(toggle.element.checked).toBe(true)
    await toggle.setValue(false)
    await flushPromises()
    expect(posted.at(-1)).toEqual({ game: null, key: 'fpsOverlay', value: 'false' })
  })

  it('has FSR 1 upscaling off by default, its sharpness shown only when on', async () => {
    const wrapper = mount(OptionsDialog, { props: { open: false } })
    await wrapper.setProps({ open: true })
    await flushPromises()
    const toggle = wrapper.get<HTMLInputElement>('input[data-option="fsr"]')
    expect(toggle.element.checked).toBe(false)
    expect(wrapper.find('input[data-option="fsrSharpness"]').exists()).toBe(false)
    await toggle.setValue(true)
    await flushPromises()
    expect(posted).toEqual([{ game: null, key: 'fsr', value: 'true' }])
    const sharpness = wrapper.get<HTMLInputElement>('input[data-option="fsrSharpness"]')
    expect(sharpness.element.value).toBe('0.2')  // Any360's default, not stored
    await sharpness.setValue('0.5')
    await flushPromises()
    expect(posted.at(-1)).toEqual({ game: null, key: 'fsrSharpness', value: '0.5' })
    await toggle.setValue(false)
    await flushPromises()
    expect(posted.at(-1)).toEqual({ game: null, key: 'fsr', value: 'false' })
    expect(wrapper.find('input[data-option="fsrSharpness"]').exists()).toBe(false)
  })

  it('lets one game override FSR 1 and go back to the global value', async () => {
    const game = { id: 'crackdown', title: 'Crackdown' } as never
    const wrapper = mount(OptionsDialog, { props: { open: false, game } })
    await wrapper.setProps({ open: true })
    await flushPromises()
    const toggle = wrapper.get<HTMLInputElement>('input[data-option="fsr"]')
    expect(toggle.element.checked).toBe(false)  // follows the global value
    await toggle.setValue(true)
    await flushPromises()
    expect(posted).toEqual([{ game: 'crackdown', key: 'fsr', value: 'true' }])
    expect(global.fsr).toBe('false')
    expect(toggle.element.checked).toBe(true)
    expect(wrapper.text()).toContain('Personnalisé')
    await wrapper.get('button[title]').trigger('click')  // the only override's "back to global"
    await flushPromises()
    expect(posted.at(-1)).toEqual({ game: 'crackdown', key: 'fsr', value: null })
    expect(toggle.element.checked).toBe(false)
  })

  it('chooses the game language, English by default, globally or for one game', async () => {
    global.gameLanguage = '1'
    const game = { id: 'crackdown', title: 'Crackdown' } as never
    const wrapper = mount(OptionsDialog, { props: { open: false, game } })
    await wrapper.setProps({ open: true })
    await flushPromises()
    await wrapper.findAll('aside button').find(b => b.text() === 'Jeu')!.trigger('click')
    const select = wrapper.get<HTMLSelectElement>('select[data-option="gameLanguage"]')
    expect(select.element.value).toBe('1')
    expect(select.findAll('option').map(o => o.text())).toContain('Français')
    expect(wrapper.text()).toContain('Langue du jeu')
    await select.setValue('4')
    await flushPromises()
    expect(posted).toEqual([{ game: 'crackdown', key: 'gameLanguage', value: '4' }])
    expect(global.gameLanguage).toBe('1')
    expect(wrapper.text()).toContain('Personnalisé')
  })

  it('greys out, for a game, the options its version does not support', async () => {
    features = ['fsr']
    const game = { id: 'splitsecond', title: 'Split/Second' } as never
    const wrapper = mount(OptionsDialog, { props: { open: false, game } })
    await wrapper.setProps({ open: true })
    await flushPromises()
    expect(wrapper.get<HTMLInputElement>('input[data-option="fsr"]').element.disabled).toBe(false)
    expect(wrapper.get<HTMLInputElement>('input[data-option="fpsOverlay"]').element.disabled).toBe(true)
    expect(wrapper.text()).toContain('Pas encore disponible pour ce jeu')
    await wrapper.findAll('aside button').find(b => b.text() === 'Jeu')!.trigger('click')
    expect(wrapper.get<HTMLSelectElement>('select[data-option="gameLanguage"]').element.disabled).toBe(true)

    // The global options stay open: they reach the games that support them.
    features = ['fsr']
    const global = mount(OptionsDialog, { props: { open: false } })
    await global.setProps({ open: true })
    await flushPromises()
    expect(global.get<HTMLInputElement>('input[data-option="fpsOverlay"]').element.disabled).toBe(false)
  })

  it('has the reduced game anti-aliasing off by default, open only for a game whose version supports it', async () => {
    const game = { id: 'crackdown', title: 'Crackdown' } as never
    features = ['fsr', 'guestMsaaOneSample']
    const wrapper = mount(OptionsDialog, { props: { open: false, game } })
    await wrapper.setProps({ open: true })
    await flushPromises()
    const toggle = wrapper.get<HTMLInputElement>('input[data-option="guestMsaaOneSample"]')
    expect(toggle.element.checked).toBe(false)
    expect(toggle.element.disabled).toBe(false)
    expect(wrapper.text()).toContain('les bords ne sont plus lissés')  // its cost is stated
    await toggle.setValue(true)
    await flushPromises()
    expect(posted).toEqual([{ game: 'crackdown', key: 'guestMsaaOneSample', value: 'true' }])

    features = ['fsr']
    const older = mount(OptionsDialog, { props: { open: false, game } })
    await older.setProps({ open: true })
    await flushPromises()
    expect(older.get<HTMLInputElement>('input[data-option="guestMsaaOneSample"]').element.disabled).toBe(true)
  })

  it('leaves the frame rate to each game by default, greyed out for a game it cannot reach', async () => {
    global.fpsLimit = '-1'
    const game = { id: 'crackdown', title: 'Crackdown' } as never
    features = ['frameRate']
    const wrapper = mount(OptionsDialog, { props: { open: false, game } })
    await wrapper.setProps({ open: true })
    await flushPromises()
    const byDefault = wrapper.get<HTMLButtonElement>('button[data-fps="-1"]')
    expect(byDefault.text()).toBe('Par défaut')
    expect(byDefault.attributes('aria-checked')).toBe('true')
    await wrapper.get('button[data-fps="30"]').trigger('click')
    await flushPromises()
    expect(posted).toEqual([{ game: 'crackdown', key: 'fpsLimit', value: '30' }])

    features = ['fsr']
    const other = mount(OptionsDialog, { props: { open: false, game } })
    await other.setProps({ open: true })
    await flushPromises()
    expect(other.findAll<HTMLButtonElement>('button[data-fps]').every(b => b.element.disabled)).toBe(true)
  })

  it('takes the whole screen in Big Picture, with its bar of what each button does', async () => {
    const router = createRouter({ history: createMemoryHistory(), routes: [{ path: '/:any(.*)', component: { render: () => null } }] })
    await router.push('/bigpicture')
    const wrapper = mount(OptionsDialog, { props: { open: false }, global: { plugins: [router] } })
    await wrapper.setProps({ open: true })
    await flushPromises()
    expect(wrapper.find('.modal-box').classes()).toContain('w-screen')
    expect(wrapper.find('[data-hints]').text()).toContain('Changer')
    // No list to open: the value between two arrows. One line per setting, nothing else to land on.
    const choice = wrapper.get<HTMLSelectElement>('select[data-option="fpsLimit"]')
    await choice.setValue('60')
    await flushPromises()
    expect(posted.at(-1)).toEqual({ game: null, key: 'fpsLimit', value: '60' })
    expect(choice.element.closest('[data-choice]')!.querySelector('[data-choice-value]')!.textContent).toBe('60')
    expect(wrapper.findAll('[data-nav-layer="content"] [data-nav]').every(e => e.element.closest('[data-nav-row]'))).toBe(true)
    await router.push('/')
    await flushPromises()
    expect(wrapper.find('.modal-box').classes()).toContain('max-w-5xl')
    expect(wrapper.find('[data-hints]').exists()).toBe(false)
  })
})
