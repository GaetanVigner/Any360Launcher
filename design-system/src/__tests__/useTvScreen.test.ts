import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { useTvScreen } from '../composables/useTvScreen'

const Screen = defineComponent({ setup: () => { useTvScreen(); return () => h('div') } })

// jsdom has no Fullscreen API: a fake one, with Keyboard Lock.
let fullscreen: Element | null
const request = vi.fn(async function (this: Element) { fullscreen = this })
const exit = vi.fn(async () => { fullscreen = null })
const lock = vi.fn(async () => {})
const unlock = vi.fn()

beforeEach(() => {
  fullscreen = null
  vi.clearAllMocks()
  Object.defineProperty(document, 'fullscreenElement', { configurable: true, get: () => fullscreen })
  Object.defineProperty(document, 'exitFullscreen', { configurable: true, value: exit })
  Object.defineProperty(document.documentElement, 'requestFullscreen', { configurable: true, value: request })
  Object.defineProperty(navigator, 'keyboard', { configurable: true, value: { lock, unlock } })
})
afterEach(() => { location.hash = '' })

const leave = async (wrapper: { unmount: () => void }, hash: string) => {
  location.hash = hash
  wrapper.unmount()
  await new Promise(r => setTimeout(r, 5))
  await flushPromises()
}

describe('useTvScreen', () => {
  it('in the desktop app the window goes full screen by itself: nothing Escape could leave', async () => {
    const shell = vi.fn(async (_url: string, _init?: RequestInit) => ({ status: 204 }))
    vi.stubGlobal('fetch', shell)
    try {
      const wrapper = mount(Screen)
      await flushPromises()
      expect(shell).toHaveBeenLastCalledWith('/__netvue/window/fullscreen/on', { method: 'POST' })
      expect(request).not.toHaveBeenCalled()
      await leave(wrapper, '#/')
      expect(shell).toHaveBeenLastCalledWith('/__netvue/window/fullscreen/off', { method: 'POST' })
    } finally {
      vi.unstubAllGlobals()
    }
  })

  it('goes full screen, keeps Escape for the screen and scales the UI while shown', async () => {
    const wrapper = mount(Screen)
    await flushPromises()
    expect(request).toHaveBeenCalledTimes(1)
    expect(lock).toHaveBeenCalledWith(['Escape'])
    expect(document.documentElement.classList).toContain('any360-tv')

    await leave(wrapper, '#/')
    expect(document.documentElement.classList).not.toContain('any360-tv')
    expect(exit).toHaveBeenCalledTimes(1)
    expect(unlock).toHaveBeenCalled()
  })

  it('stays full screen from one TV screen to another (Big Picture to its store or controls)', async () => {
    const first = mount(Screen)
    await flushPromises()
    await leave(first, '#/bigpicture/store')
    const second = mount(Screen)
    await flushPromises()
    expect(exit).not.toHaveBeenCalled()
    expect(request).toHaveBeenCalledTimes(1) // already full screen
    await leave(second, '#/store')
    expect(exit).toHaveBeenCalledTimes(1)
  })

  it('takes full screen back when the browser drops it (Escape in WebKitGTK), not once left', async () => {
    vi.spyOn(document, 'hasFocus').mockReturnValue(true)
    location.hash = '#/bigpicture'
    const wrapper = mount(Screen)
    await flushPromises()
    request.mockRejectedValueOnce(new TypeError('needs a gesture'))
    fullscreen = null
    document.dispatchEvent(new Event('fullscreenchange'))
    await flushPromises()
    expect(fullscreen).toBeNull() // refused: the next key or click asks again
    window.dispatchEvent(new KeyboardEvent('keyup', { key: 'Escape' }))
    await flushPromises()
    expect(fullscreen).not.toBeNull()

    await leave(wrapper, '#/')
    request.mockClear()
    document.dispatchEvent(new Event('fullscreenchange'))
    window.dispatchEvent(new KeyboardEvent('keyup', { key: 'a' }))
    expect(request).not.toHaveBeenCalled()
  })

  it('without a user gesture (refused), the window stays as it is and the screen still works', async () => {
    request.mockRejectedValueOnce(new TypeError('Permissions check failed'))
    const wrapper = mount(Screen)
    await flushPromises()
    expect(document.documentElement.classList).toContain('any360-tv')
    expect(lock).not.toHaveBeenCalled()
    await leave(wrapper, '#/')
    expect(exit).not.toHaveBeenCalled()
  })
})
