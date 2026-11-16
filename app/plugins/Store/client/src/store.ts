import type { Job } from '@any360/launcher'

/** The Store module's API (/api/Store/…). */

export type TitleState = 'available' | 'needs-disc' | 'needs-build' | 'installed'

// Jobs look the same everywhere: the core's (disc activation) and the store's (download).
export { jobPercent, jobText, type Job } from '@any360/launcher'

export interface StoreTitle {
  id: string
  title: string
  titleId?: string | null
  repo: string
  description?: string | null
  state: TitleState
  version?: string | null
  job?: Job | null
  coverUrl?: string | null
  heroUrl?: string | null
}

export interface StoreCatalog {
  titles: StoreTitle[]
  problem?: string | null
  source: string
}

export interface StoreResult {
  ok: boolean
  error?: string | null
}

const base = '/api/Store'

async function post<T>(action: string, body: object): Promise<T> {
  const response = await fetch(`${base}/${action}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })
  return (await response.json()) as T
}

export async function getCatalog(): Promise<StoreCatalog> {
  return (await (await fetch(`${base}/catalog`)).json()) as StoreCatalog
}

export async function getJobs(): Promise<Job[]> {
  return (await (await fetch(`${base}/jobs`)).json()) as Job[]
}

export const install = (id: string) => post<StoreResult>('install', { id })
export const activate = (id: string, path: string) => post<StoreResult>('activate', { id, path })
export const cancel = (id: string) => post<StoreResult>('cancel', { id })

/** The system's file dialog for a disc image: the chosen path, or null. */
export async function pickDisc(): Promise<string | null> {
  return (await post<{ path?: string | null }>('pick', {})).path ?? null
}

/** "1,2 Go / 6,6 Go", "34 %". */
/** What a title's state means, and the next step. */
export const stateLabel: Record<TitleState, { badge: string; kind: string }> = {
  available: { badge: 'Disponible', kind: 'badge-ghost' },
  'needs-build': { badge: 'À télécharger', kind: 'badge-ghost' },
  'needs-disc': { badge: 'Disque requis', kind: 'badge-warning badge-soft' },
  installed: { badge: 'Installé', kind: 'badge-success badge-soft' },
}
