import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, nextTick, ref } from 'vue'
import { mount, type VueWrapper } from '@vue/test-utils'
import { useSpatialNav } from '../composables/useSpatialNav'
import { isMirroredPadKey, notePadInput, PAD_QUIET_MS, resetPadActivity } from '../composables/padActivity'

/**
 * A settings window as Big Picture shows it: a layer of categories (m1..m3, m2
 * the current one) and under it a layer of settings, one per line.
 */
let wrapper: VueWrapper | undefined
const onBack = vi.fn()
const reset = vi.fn()
const press = vi.fn()

function settings() {
  const api: Partial<ReturnType<typeof useSpatialNav>> = {}
  const nav = { 'data-nav': '' }
  const Screen = defineComponent({
    setup() {
      const root = ref<HTMLElement | null>(null)
      Object.assign(api, useSpatialNav(root, { onBack }))
      const category = (id: string, extra: Record<string, string> = {}) => h('button', { id, ...nav, 'data-nav-enter': 'content', ...extra }, id)
      const row = (id: string, children: unknown[], kind = '') => h('div', { id, 'data-nav-row': kind, tabindex: -1 }, children as never)
      return () => h('div', { ref: root }, [
        h('aside', { 'data-nav-layer': 'menu' }, [category('m1'), category('m2', { 'aria-current': 'true' }), category('m3')]),
        h('section', { 'data-nav-layer': 'content', 'data-nav-back': 'menu' }, [
          row('scale', [h('input', { type: 'range', min: 1, max: 3, value: 2, ...nav }), h('button', { 'data-nav-secondary': '', onClick: reset })]),
          row('off', [h('input', { type: 'checkbox', disabled: true, ...nav })]),
          row('choice', [h('select', nav, ['x', 'y', 'z'].map(v => h('option', { value: v }, v)))]),
          row('toggle', [h('input', { type: 'checkbox', ...nav })]),
          row('text', [h('input', { id: 'field', type: 'text', ...nav })]),
          row('two', [h('button', { id: 'b1', ...nav, onClick: press }), h('button', { id: 'b2', ...nav })]),
          row('title', [h('button', { id: 'only', ...nav, onClick: press })], 'enter'),
        ]),
      ])
    },
  })
  wrapper = mount(Screen, { attachTo: document.body })
  for (const el of document.querySelectorAll<HTMLElement>('body *')) {
    Object.defineProperty(el, 'offsetParent', { configurable: true, get: () => document.body }) // jsdom has no layout
    el.scrollIntoView = () => {}
  }
  return api as ReturnType<typeof useSpatialNav>
}

const input = (row: string) => document.querySelector<HTMLInputElement>(`#${row} input, #${row} select`)!
const focus = (id: string) => document.getElementById(id)!.focus()
const focused = () => (document.activeElement as HTMLElement).id
const key = (k: string) => {
  const event = new KeyboardEvent('keydown', { key: k, cancelable: true, bubbles: true })
  window.dispatchEvent(event)
  return event
}

beforeEach(() => { resetPadActivity(); vi.clearAllMocks() })
afterEach(() => wrapper?.unmount())

describe('controller navigation in a settings window', () => {
  it('a layer is left with B only: no direction gets out of it', () => {
    const nav = settings()
    focus('m1')
    nav.move('right'); expect(focused()).toBe('m1')
    nav.move('down'); nav.move('down'); nav.move('down'); expect(focused()).toBe('m3')
    focus('scale')
    for (let i = 0; i < 4; i++) nav.move('left')
    expect(focused()).toBe('scale') // the slider at its end: focus does not leave
    nav.move('up'); expect(focused()).toBe('scale')
  })

  it('A enters the settings of a category, B comes back to it, then closes', async () => {
    const nav = settings()
    focus('m2')
    nav.confirm()
    await nextTick()
    expect(focused()).toBe('scale')
    nav.move('down')
    nav.back(); expect(focused()).toBe('m2')
    expect(onBack).not.toHaveBeenCalled()
    nav.back(); expect(onBack).toHaveBeenCalledTimes(1)
  })

  it('goes through the settings line by line, none skipped, and back the same way', () => {
    const nav = settings()
    const rows = ['scale', 'off', 'choice', 'toggle', 'text', 'two', 'title']
    focus('scale')
    for (const id of rows.slice(1)) { nav.move('down'); expect(focused()).toBe(id) }
    for (const id of rows.slice(0, -1).reverse()) { nav.move('up'); expect(focused()).toBe(id) }
    expect(input('scale').value).toBe('2') // moving changes nothing
    expect(input('toggle').checked).toBe(false)
  })

  it('left / right change the value of the selected line; A switches, or goes to the next value and round', () => {
    const nav = settings()
    focus('scale')
    nav.move('right'); nav.move('right'); expect(input('scale').value).toBe('3')
    nav.confirm(); expect(focused()).toBe('scale')
    focus('choice')
    nav.move('right'); expect(input('choice').value).toBe('y')
    nav.confirm(); expect(input('choice').value).toBe('z')
    nav.confirm(); expect(input('choice').value).toBe('x')
    focus('toggle')
    nav.move('right'); expect(input('toggle').checked).toBe(true)
    nav.move('right'); expect(input('toggle').checked).toBe(true)
    nav.confirm(); expect(input('toggle').checked).toBe(false)
    expect(focused()).toBe('toggle')
  })

  it('a text field, several buttons or a title are a layer of their own: A in, B out', () => {
    const nav = settings()
    focus('text')
    nav.confirm(); expect(focused()).toBe('field')
    nav.move('down'); expect(focused()).toBe('field')
    nav.back(); expect(focused()).toBe('text')
    focus('two')
    nav.confirm(); expect(focused()).toBe('b1')
    expect(press).not.toHaveBeenCalled()
    nav.move('down'); expect(focused()).toBe('b2')
    nav.back(); expect(focused()).toBe('two')
    focus('title')
    nav.confirm(); expect(focused()).toBe('only')
    expect(press).not.toHaveBeenCalled()
    nav.confirm(); expect(press).toHaveBeenCalledTimes(1)
  })

  it('X presses the second action of the line, and nothing on a line without one', () => {
    const nav = settings()
    focus('scale')
    expect(nav.secondary()).toBe(true)
    expect(reset).toHaveBeenCalledTimes(1)
    expect(focused()).toBe('scale')
    focus('toggle')
    expect(nav.secondary()).toBe(false)
  })

  it("drops Steam's keyboard mirror of a controller press: one press, one move; B once", () => {
    settings()
    focus('scale')
    key('ArrowDown'); expect(focused()).toBe('off') // keyboard alone: moves

    notePadInput() // the controller handled this press itself
    const mirrored = key('ArrowDown')
    expect(focused()).toBe('off')
    expect(mirrored.defaultPrevented).toBe(true)
    expect(key('Enter').defaultPrevented).toBe(true) // no second click on the focused setting
    key('Escape'); expect(focused()).toBe('off')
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
