import { describe, expect, it } from 'vitest'
import { formatPlaytime, hueOf, percent } from '../format'
import { locale } from '../i18n'

describe('formatPlaytime', () => {
  // Intl separates a number from its unit with a (narrow) no-break space.
  const shown = (minutes: number) => formatPlaytime(minutes).replace(/\s/g, ' ')

  it('shows minutes under an hour', () => {
    expect(shown(0)).toBe('0 min')
    expect(shown(59)).toBe('59 min')
  })

  it("shows hours with one decimal under ten hours, rounded after, in the launcher's language", () => {
    expect(shown(60)).toBe('1 h')
    expect(shown(90)).toBe('1,5 h')
    expect(shown(1460)).toBe('24 h')
    locale.value = 'en'
    try {
      expect(shown(90)).toBe('1.5 hr')
      expect(shown(30)).toBe('30 min')
    } finally {
      locale.value = 'fr'
    }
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
