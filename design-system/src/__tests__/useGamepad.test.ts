import { afterEach, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { mount } from '@vue/test-utils'
import { useGamepad } from '../composables/useGamepad'

afterEach(() => vi.unstubAllGlobals())

function pad(held: number[]): Gamepad {
  return { connected: true, axes: [0, 0], buttons: Array.from({ length: 17 }, (_, i) => ({ pressed: held.includes(i) })) } as unknown as Gamepad
}

it('takes no press from a button already held when the screen opens (the B that left the previous screen)', () => {
  let frames: FrameRequestCallback[] = []
  vi.stubGlobal('requestAnimationFrame', (f: FrameRequestCallback) => (frames.push(f), frames.length))
  vi.stubGlobal('cancelAnimationFrame', () => {})
  let connected = [pad([1])] // B held
  Object.defineProperty(navigator, 'getGamepads', { value: () => connected, configurable: true })
  const back = vi.fn()
  const frame = () => { const f = frames; frames = []; f.forEach(x => x(performance.now())) }
  const wrapper = mount(defineComponent({ setup() { useGamepad({ move: () => {}, back }); return () => h('div') } }))
  frame()
  frame()
  expect(back).not.toHaveBeenCalled()
  connected = [pad([])]
  frame()
  connected = [pad([1])] // pressed again: now it is a press
  frame()
  expect(back).toHaveBeenCalledTimes(1)
  wrapper.unmount()
})
