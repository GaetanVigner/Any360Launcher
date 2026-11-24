import { relativeDate } from '@any360/ui'
import { t } from './i18n'

/** The Screenshots module's API (/api/Screenshots/…). */

export interface Screenshot {
  name: string
  /** The image (the core's user-image route, dated so a new file gets a new URL). */
  url: string
  /** ISO 8601, UTC. */
  takenAt: string
  bytes: number
}

export interface ScreenshotList {
  items: Screenshot[]
  /** The folder on disk; null when the game has no user data folder. */
  folder?: string | null
}

export async function getScreenshots(gameId: string): Promise<ScreenshotList> {
  return (await (await fetch(`/api/Screenshots/list?id=${encodeURIComponent(gameId)}`)).json()) as ScreenshotList
}

/** Opens the game's screenshot folder in the system's file manager; the error, if it could not. */
export async function openFolder(gameId: string): Promise<string | null> {
  const response = await fetch('/api/Screenshots/open', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ id: gameId }),
  })
  const result = (await response.json()) as { ok: boolean; error?: string | null }
  return result.ok ? null : (result.error ?? t('screenshots.openFolderFailed'))
}

/** "yesterday", "3 days ago"… (in the current language) for the viewer's caption. */
export function takenLabel(shot: Screenshot): string {
  return relativeDate(shot.takenAt) ?? ''
}

/** The index after a step of `delta` in a list of `count`, wrapping around. */
export function step(index: number, delta: number, count: number): number {
  return count > 0 ? (((index + delta) % count) + count) % count : 0
}

/** How many thumbnails the section shows before "Tout voir". */
export const PREVIEW = 8
