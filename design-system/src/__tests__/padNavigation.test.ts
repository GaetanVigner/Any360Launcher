import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, ref } from 'vue'
import { mount, type VueWrapper } from '@vue/test-utils'
import { useSpatialNav } from '../composables/useSpatialNav'
import { isMirroredPadKey, notePadInput, PAD_QUIET_MS, resetPadActivity } from '../composables/padActivity'

/**
 * A settings window as Big Picture shows it: a menu column (m1..m3, m2 the
 * current category) and a content column (c1..c4) whose B goes back to the menu.
 *   m1   c1
 *   m2   c2
 *   m3   c3
 *        c4
 */
let wrapper: VueWrapper | undefined
const onBack = vi.fn()

function settings() {
  const api: Partial<ReturnType<typeof useSpatialNav>> = {}
  const Screen = defineComponent({
    setup() {
      const root = ref<HTMLElement | null>(null)
      Object.assign(api, useSpatialNav(root, { onBack }))
      const stop = (id: string, extra: Record<string, string> = {}) => h('button', { id, 'data-nav': '', ...extra }, id)
      return () => h('div', { ref: root }, [
        h('aside', { 'data-nav-group': 'menu' }, [stop('m1'), stop('m2', { 'aria-current': 'true' }), stop('m3')]),
        h('section', { 'data-nav-group': 'content', 'data-nav-back': 'menu' }, ['c1', 'c2', 'c3', 'c4'].map(id => stop(id))),
      ])
    },
  })
  wrapper = mount(Screen, { attachTo: document.body })
  // Menu at x=0 rows 0..2 (y 50, 100, 150); content far right at x=900, rows y 40, 120, 200, 280.
  const place: Record<string, [number, number]> = {
    m1: [0, 50], m2: [0, 100], m3: [0, 150], c1: [900, 40], c2: [900, 120], c3: [900, 200], c4: [900, 280],
  }
  for (const [id, [x, y]] of Object.entries(place)) {
    const el = document.getElementById(id)!
    el.getBoundingClientRect = () => ({ left: x, top: y, width: 100, height: 30, right: x + 100, bottom: y + 30, x, y, toJSON() {} }) as DOMRect
    Object.defineProperty(el, 'offsetParent', { get: () => document.body })
    el.scrollIntoView = () => {}
  }
  return api as ReturnType<typeof useSpatialNav>
}

const focus = (id: string) => document.getElementById(id)!.focus()
const focused = () => (document.activeElement as HTMLElement).id
const key = (k: string) => {
  const event = new KeyboardEvent('keydown', { key: k, cancelable: true, bubbles: true })
  window.dispatchEvent(event)
  return event
}

beforeEach(() => { resetPadActivity(); onBack.mockClear() })
afterEach(() => wrapper?.unmount())

describe('controller navigation in a settings window', () => {
  it('up / down stay in their column, the end of the menu included; left / right change column', () => {
    const nav = settings()
    focus('m1')
    nav.move('down'); expect(focused()).toBe('m2')
    nav.move('down'); expect(focused()).toBe('m3')
    nav.move('down'); expect(focused()).toBe('m3') // end of the menu: stays
    focus('c1')
    nav.move('down'); expect(focused()).toBe('c2')
    nav.move('right'); expect(focused()).toBe('c2') // nothing to the right: stays
    nav.move('left'); expect(focused()).toBe('m2')
  })

  it('B in the settings goes back to the current category, then closes / leaves', () => {
    const nav = settings()
    focus('c3')
    nav.back(); expect(focused()).toBe('m2')
    expect(onBack).not.toHaveBeenCalled()
    nav.back(); expect(onBack).toHaveBeenCalledTimes(1)
  })

  it("drops Steam's keyboard mirror of a controller press: one press, one move; B once", () => {
    settings()
    focus('c1')
    key('ArrowDown'); expect(focused()).toBe('c2') // keyboard alone: moves

    notePadInput() // the controller handled this press itself
    const mirrored = key('ArrowDown')
    expect(focused()).toBe('c2')
    expect(mirrored.defaultPrevented).toBe(true)
    expect(key('Enter').defaultPrevented).toBe(true) // no second click on the focused setting
    key('Escape'); expect(focused()).toBe('c2')
    expect(onBack).not.toHaveBeenCalled()
  })

  it('a key is the keyboard again once the controller has been left alone', () => {
    const now = 10_000
    notePadInput(now)
    const arrow = new KeyboardEvent('keydown', { key: 'ArrowUp' })
    expect(isMirroredPadKey(arrow, now + 100)).toBe(true)
    expect(isMirroredPadKey(arrow, now + PAD_QUIET_MS + 1)).toBe(false)
    expect(isMirroredPadKey(new KeyboardEvent('keydown', { key: 'a' }), now + 100)).toBe(false) // typing is never dropped
  })
})
