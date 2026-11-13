import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import BigPictureOptions from './BigPictureOptions.vue'
import register, { openOnTv } from './index'

function backend(environment: object | null, global: Record<string, string> = {}) {
  const posted: unknown[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (init?.body) posted.push(JSON.parse(init.body as string))
    if (url === '/api/launcher/environment') {
      if (!environment) throw new TypeError('offline')
      return new Response(JSON.stringify(environment))
    }
    return new Response(JSON.stringify({ global, overrides: {}, arguments: [] }))
  }))
  return posted
}

const tv = { edition: 'Steam', os: 'linux', steam: true, tv: true }

beforeEach(() => {
  location.hash = '#/'
})
afterEach(() => vi.unstubAllGlobals())

describe('Big Picture at start-up', () => {
  it('opens on a Steam Deck / in Steam game mode', async () => {
    backend(tv)
    expect(await openOnTv()).toBe(true)
    expect(location.hash).toBe('#/bigpicture')
  })

  it('stays on the desktop elsewhere, when turned off, or when the core is unreachable', async () => {
    backend({ ...tv, tv: false })
    expect(await openOnTv()).toBe(false)
    backend(tv, { bigPictureOnTv: 'false' })
    expect(await openOnTv()).toBe(false)
    backend(null)
    expect(await openOnTv()).toBe(false)
    expect(location.hash).toBe('#/')
  })

  it('register() checks it once, with its route, button and options', async () => {
    backend(tv)
    const host = { addRoute: vi.fn(), registerExtension: vi.fn() }
    register(host as any)
    await flushPromises()
    expect(host.addRoute).toHaveBeenCalledWith(expect.objectContaining({ path: '/bigpicture', meta: { fullscreen: true } }))
    expect(host.registerExtension).toHaveBeenCalledWith('launcher.options.interface', BigPictureOptions)
    expect(location.hash).toBe('#/bigpicture')
  })
})

describe('BigPictureOptions', () => {
  it('shows both switches on by default and saves a change', async () => {
    const posted = backend(tv)
    const wrapper = mount(BigPictureOptions)
    await flushPromises()
    const toggles = wrapper.findAll('input[type="checkbox"]')
    expect(toggles.map(t => (t.element as HTMLInputElement).checked)).toEqual([true, true])

    await toggles[1]!.setValue(false)
    await flushPromises()
    expect(posted.at(-1)).toEqual({ game: null, key: 'bigPictureOnTv', value: 'false' })
  })
})
