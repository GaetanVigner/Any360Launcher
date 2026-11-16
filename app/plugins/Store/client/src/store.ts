/** The Store module's API (/api/Store/…). */

export type TitleState = 'available' | 'needs-disc' | 'needs-build' | 'installed'

export interface Job {
  titleId: string
  kind: 'install' | 'activate'
  phase: string
  done: number
  total: number
  status: 'running' | 'done' | 'error' | 'cancelled'
  message?: string | null
}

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
export function jobText(job: Job): string {
  if (job.total <= 0) {
    return job.phase
  }
  const gb = (bytes: number) => `${(bytes / 2 ** 30).toFixed(1).replace('.', ',')} Go`
  const mb = (bytes: number) => `${Math.round(bytes / 2 ** 20)} Mo`
  const size = job.total >= 2 ** 30 ? gb : mb
  return `${job.phase} — ${size(job.done)} / ${size(job.total)}`
}

export function jobPercent(job: Job): number | undefined {
  return job.total > 0 ? Math.min(100, Math.round((job.done / job.total) * 100)) : undefined
}

/** What a title's state means, and the next step. */
export const stateLabel: Record<TitleState, { badge: string; kind: string }> = {
  available: { badge: 'Disponible', kind: 'badge-ghost' },
  'needs-build': { badge: 'À télécharger', kind: 'badge-ghost' },
  'needs-disc': { badge: 'Disque requis', kind: 'badge-warning badge-soft' },
  installed: { badge: 'Installé', kind: 'badge-success badge-soft' },
}
