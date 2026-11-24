import { formatNumber } from '@any360/ui'
import { t } from './i18n'

/** The Saves module's API (/api/Saves/…). */

export interface Snapshot {
  name: string
  /** ISO date. */
  date: string
  reason: string
  hash: string
  size: number
}

export interface SaveState {
  tracked: boolean
  folder?: string | null
  snapshots: Snapshot[]
  syncFolder?: string | null
  sync: { lastSyncedHash?: string | null; lastSync?: string | null; lastStatus?: string | null; lastMessage?: string | null }
}

export interface SaveResult {
  ok: boolean
  message: string
}

const base = '/api/Saves'

export async function getState(id: string): Promise<SaveState> {
  return (await (await fetch(`${base}/state?id=${encodeURIComponent(id)}`)).json()) as SaveState
}

async function post(action: string, body: object): Promise<SaveResult> {
  try {
    const response = await fetch(`${base}/${action}`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
    })
    return (await response.json()) as SaveResult
  } catch (e) {
    return { ok: false, message: t('saves.unreachable', { error: (e as Error).message }) }
  }
}

export const snapshotNow = (id: string) => post('snapshot', { id })
export const restore = (id: string, name: string) => post('restore', { id, name })
export const syncNow = (id: string) => post('sync', { id })

/** "4,2 Ko", "1,3 Mo" (4.2 KB, 1.3 MB), in the current language. */
export function formatSize(bytes: number): string {
  const units = ['bytes', 'kb', 'mb', 'gb']
  let value = bytes
  let unit = 0
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024
    unit++
  }
  const shown = unit === 0 ? formatNumber(value) : formatNumber(value, { minimumFractionDigits: 1, maximumFractionDigits: 1 })
  return t(`saves.size.${units[unit]}`, { value: shown })
}

/** What the last sync did, as a badge. */
export function syncBadge(status?: string | null): { label: string; kind: string } {
  switch (status) {
    case 'uploaded':
    case 'downloaded':
    case 'unchanged':
      return { label: t('saves.badge.synced'), kind: 'badge-success' }
    case 'conflict':
      return { label: t('saves.badge.conflict'), kind: 'badge-warning' }
    case 'error':
      return { label: t('saves.badge.error'), kind: 'badge-error' }
    default:
      return { label: t('saves.badge.never'), kind: 'badge-ghost' }
  }
}
