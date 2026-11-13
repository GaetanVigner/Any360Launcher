/** Display helpers shared by components (French UI strings for now). */

export function formatPlaytime(minutes: number): string {
  if (minutes < 60) {
    return `${minutes} min`
  }

  const hours = minutes / 60
  return hours < 10 ? `${hours.toFixed(1).replace('.', ',')} h` : `${Math.round(hours)} h`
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
