import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory, createRouter } from 'vue-router'
import OptionsDialog from '../components/OptionsDialog.vue'

// The options window's Vidéo rows: Any360's frame counter (fpsOverlay, passed as --any360_fps_overlay=true by the core).
let global: Record<string, string>
let posted: { game: string | null; key: string; value: string | null }[]

beforeEach(() => {
  global = { fpsOverlay: 'false', vsync: 'true' }
  posted = []
  if (!HTMLDialogElement.prototype.showModal) HTMLDialogElement.prototype.showModal = function () {}
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (init?.method === 'POST') {
      const change = JSON.parse(String(init.body))
      posted.push(change)
      global[change.key] = change.value
      return new Response('{}')
    }
    expect(url).toContain('/api/launcher/options')
    return new Response(JSON.stringify({ global, overrides: {}, arguments: [] }))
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

  it('takes the whole screen in Big Picture, with its bar of what each button does', async () => {
    const router = createRouter({ history: createMemoryHistory(), routes: [{ path: '/:any(.*)', component: { render: () => null } }] })
    await router.push('/bigpicture')
    const wrapper = mount(OptionsDialog, { props: { open: false }, global: { plugins: [router] } })
    await wrapper.setProps({ open: true })
    await flushPromises()
    expect(wrapper.find('.modal-box').classes()).toContain('w-screen')
    expect(wrapper.find('[data-hints]').text()).toContain('Changer')
    await router.push('/')
    await flushPromises()
    expect(wrapper.find('.modal-box').classes()).toContain('max-w-5xl')
    expect(wrapper.find('[data-hints]').exists()).toBe(false)
  })
})
