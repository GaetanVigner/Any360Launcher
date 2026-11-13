import { describe, expect, it } from 'vitest'
import { formatPlaytime, hueOf, percent } from '../format'

describe('formatPlaytime', () => {
  it('shows minutes under an hour', () => {
    expect(formatPlaytime(0)).toBe('0 min')
    expect(formatPlaytime(59)).toBe('59 min')
  })

  it('shows hours with one French decimal under ten hours, rounded after', () => {
    expect(formatPlaytime(60)).toBe('1,0 h')
    expect(formatPlaytime(90)).toBe('1,5 h')
    expect(formatPlaytime(1460)).toBe('24 h')
  })
})

describe('percent', () => {
  it('rounds and never divides by zero', () => {
    expect(percent(1, 3)).toBe(33)
    expect(percent(5, 0)).toBe(0)
  })
})

describe('hueOf', () => {
  it('is stable for an id and stays in 0..359', () => {
    expect(hueOf('crackdown')).toBe(hueOf('crackdown'))
    for (const id of ['a', 'crackdown', 'the-simpsons-game', 'x'.repeat(200)]) {
      expect(hueOf(id)).toBeGreaterThanOrEqual(0)
      expect(hueOf(id)).toBeLessThan(360)
    }
  })
})
