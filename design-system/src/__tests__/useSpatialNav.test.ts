import { afterEach, describe, expect, it } from 'vitest'
import { defineComponent, h, ref } from 'vue'
import { mount, type VueWrapper } from '@vue/test-utils'
import { adjust, useSpatialNav } from '../composables/useSpatialNav'

// Two lines (data-nav-line) of three stops:
//   a b c
//   d e f
let wrapper: VueWrapper | undefined

/** jsdom has no layout: nothing is "visible" by itself. */
function shown(within: HTMLElement) {
  for (const el of [within, ...within.querySelectorAll<HTMLElement>('*')]) {
    Object.defineProperty(el, 'offsetParent', { configurable: true, get: () => document.body })
    el.scrollIntoView = () => {}
  }
}

function grid(onBack?: () => void) {
  const api: { move?: ReturnType<typeof useSpatialNav>['move'] } = {}
  const Grid = defineComponent({
    setup() {
      const root = ref<HTMLElement | null>(null)
      api.move = useSpatialNav(root, { onBack }).move
      return () => h('div', { ref: root }, [['a', 'b', 'c'], ['d', 'e', 'f']].map(line =>
        h('div', { 'data-nav-line': '' }, line.map(id => h('button', { id, 'data-nav': '' }, id)))))
    },
  })
  wrapper = mount(Grid, { attachTo: document.body })
  shown(wrapper.element as HTMLElement)
  return api
}

const focus = (id: string) => (document.getElementById(id) as HTMLElement).focus()
const focused = () => (document.activeElement as HTMLElement).id

afterEach(() => wrapper?.unmount())

describe('useSpatialNav', () => {
  it('focuses the first stop when nothing is focused yet', () => {
    const api = grid()
    api.move!('right')
    expect(focused()).toBe('a')
  })

  it('moves along a line and from line to line; going back returns to the starting point', () => {
    const api = grid()
    focus('b')
    api.move!('right'); expect(focused()).toBe('c')
    api.move!('left'); expect(focused()).toBe('b')
    api.move!('down'); expect(focused()).toBe('d') // a line not visited yet: its first stop
    api.move!('right'); expect(focused()).toBe('e')
    api.move!('up'); expect(focused()).toBe('b') // where the line was left
    api.move!('down'); expect(focused()).toBe('e')
    api.move!('down'); expect(focused()).toBe('e') // the last line
  })

  it('stays put at an edge and reports it', () => {
    const api = grid()
    focus('c')
    expect(api.move!('right')).toBe(false)
    expect(focused()).toBe('c')
  })

  it('skips disabled stops', () => {
    const api = grid()
    ;(document.getElementById('b') as HTMLButtonElement).disabled = true
    focus('a')
    api.move!('right')
    expect(focused()).toBe('c')
  })

  it('arrow keys drive it and Escape goes back', () => {
    let back = 0
    grid(() => back++)
    focus('a')
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }))
    expect(focused()).toBe('b')
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
    expect(back).toBe(1)
  })

  it('can start from a central item instead of the first in DOM order', () => {
    const api: { move?: ReturnType<typeof useSpatialNav>['move'] } = {}
    const Screen = defineComponent({
      setup() {
        const root = ref<HTMLElement | null>(null)
        api.move = useSpatialNav(root, { start: () => document.getElementById('center') }).move
        return () => h('div', { ref: root }, ['menu', 'center'].map(id => h('button', { id, 'data-nav': '' }, id)))
      },
    })
    wrapper = mount(Screen, { attachTo: document.body })
    shown(wrapper.element as HTMLElement)
    api.move!('down')
    expect(focused()).toBe('center')
  })

  it('keeps focus inside an open window, and B closes it before leaving', () => {
    let back = 0
    const api = grid(() => back++)
    const dialog = document.createElement('dialog')
    dialog.innerHTML = '<button id="ok" data-nav>OK</button>'
    document.body.appendChild(dialog)
    dialog.setAttribute('open', '')
    dialog.close = () => dialog.removeAttribute('open')
    const ok = document.getElementById('ok')!
    Object.defineProperty(ok, 'offsetParent', { get: () => document.body })
    ok.scrollIntoView = () => {}

    focus('a')
    api.move!('right')
    expect(focused()).toBe('ok') // the grid behind is out of reach

    const escape = new KeyboardEvent('keydown', { key: 'Escape', cancelable: true })
    window.dispatchEvent(escape)
    expect(escape.defaultPrevented).toBe(true) // the browser would close one more layer
    expect(dialog.hasAttribute('open')).toBe(false)
    expect(back).toBe(0)
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
    expect(back).toBe(1)
    dialog.remove()
  })

  it('stops listening once unmounted', () => {
    grid()
    focus('a')
    wrapper!.unmount()
    wrapper = undefined
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }))
    expect(document.activeElement).toBe(document.body)
  })
})

describe('adjust', () => {
  it('steps a slider and a list with left / right, firing change, and stops at their ends', () => {
    const range = Object.assign(document.createElement('input'), { type: 'range', min: '1', max: '3', step: '1', value: '2' })
    const changes: string[] = []
    range.addEventListener('change', () => changes.push(range.value))
    expect(adjust(range, 1)).toBe(true)
    expect(adjust(range, 1)).toBe(false) // at its end: focus may move on
    expect(adjust(range, -1)).toBe(true)
    expect(changes).toEqual(['3', '2'])

    const select = document.createElement('select')
    for (const v of ['1', '2', '4']) select.add(new Option(v, v))
    select.selectedIndex = 0
    expect(adjust(select, -1)).toBe(false)
    expect(adjust(select, 1)).toBe(true)
    expect(select.value).toBe('2')
    expect(adjust(document.createElement('button'), 1)).toBe(false)

    const toggle = Object.assign(document.createElement('input'), { type: 'checkbox' })
    expect(adjust(toggle, -1)).toBe(false) // already off
    expect(adjust(toggle, 1)).toBe(true)
    expect(toggle.checked).toBe(true)
  })
})

