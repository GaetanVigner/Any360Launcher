import { locale } from './i18n'

/** Display helpers shared by components, in the launcher's language (i18n.ts). */

/** Playtime: minutes under an hour, then hours (one decimal under ten). */
export function formatPlaytime(minutes: number): string {
  const unit = (value: number, name: 'minute' | 'hour', digits: number) =>
    new Intl.NumberFormat(locale.value, { style: 'unit', unit: name, unitDisplay: 'short', maximumFractionDigits: digits }).format(value)
  if (minutes < 60) {
    return unit(minutes, 'minute', 0)
  }

  const hours = minutes / 60
  return hours < 10 ? unit(Math.round(hours * 10) / 10, 'hour', 1) : unit(Math.round(hours), 'hour', 0)
}

export function percent(part: number, total: number): number {
  return total === 0 ? 0 : Math.round((part / total) * 100)
}

/**
 * A stable hue per game, for generated covers. Pure presentation: the
 * launcher shows real artwork from the game's repository when it has some.
 */
export function hueOf(id: string): number {
  let hash = 0
  for (const char of id) {
    hash = (hash * 31 + char.charCodeAt(0)) | 0
  }

  return Math.abs(hash) % 360
}
