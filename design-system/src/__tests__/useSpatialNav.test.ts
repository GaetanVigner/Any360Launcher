import { afterEach, describe, expect, it } from 'vitest'
import { defineComponent, h, ref } from 'vue'
import { mount, type VueWrapper } from '@vue/test-utils'
import { adjust, useSpatialNav } from '../composables/useSpatialNav'

// A 3x2 grid of focus stops at known positions (jsdom has no layout):
//   a b c
//   d e f
let wrapper: VueWrapper | undefined

function grid(onBack?: () => void) {
  const api: { move?: ReturnType<typeof useSpatialNav>['move'] } = {}
  const Grid = defineComponent({
    setup() {
      const root = ref<HTMLElement | null>(null)
      api.move = useSpatialNav(root, { onBack }).move
      return () => h('div', { ref: root }, ['a', 'b', 'c', 'd', 'e', 'f'].map(id => h('button', { id, 'data-nav': '' }, id)))
    },
  })
  wrapper = mount(Grid, { attachTo: document.body })
  wrapper.findAll('button').forEach((b, i) => {
    const el = b.element as HTMLElement
    const x = (i % 3) * 100
    const y = Math.floor(i / 3) * 100
    el.getBoundingClientRect = () => ({ left: x, top: y, width: 80, height: 80, right: x + 80, bottom: y + 80, x, y, toJSON() {} }) as DOMRect
    Object.defineProperty(el, 'offsetParent', { get: () => document.body })
    el.scrollIntoView = () => {}
  })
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

  it('moves to the nearest stop in the pressed direction', () => {
    const api = grid()
    focus('a')
    api.move!('right'); expect(focused()).toBe('b')
    api.move!('down'); expect(focused()).toBe('e')
    api.move!('left'); expect(focused()).toBe('d')
    api.move!('up'); expect(focused()).toBe('a')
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
    wrapper.findAll('button').forEach(b => Object.defineProperty(b.element, 'offsetParent', { get: () => document.body }))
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
    ok.getBoundingClientRect = () => ({ left: 0, top: 0, width: 10, height: 10, right: 10, bottom: 10, x: 0, y: 0, toJSON() {} }) as DOMRect

    focus('a')
    api.move!('right')
    expect(focused()).toBe('ok') // the grid behind is out of reach

    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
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
  })
})

