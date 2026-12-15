import { formatNumber } from '@any360/ui'
import type { Job } from '@any360/launcher'

/** The Content module's API (/api/Content/…). */

export interface Pack {
  /** The package's content ID, 40 hex digits: its folder's name. */
  contentId: string
  name: string
  installed: boolean
  bytes: number
  /** Listed in the game's manifest (the catalog's "dlc"). */
  known: boolean
  /** Needs a title update this port does not run: it cannot be installed. */
  requiresTitleUpdate: boolean
}

export interface ContentList {
  /** False when the game has no user data folder or title ID (`reason` says which): nothing can be added. */
  supported: boolean
  reason?: string | null
  /** Where the packs are on disk. */
  folder?: string | null
  /** The game is running: packs cannot change until it ends. */
  running: boolean
  packs: Pack[]
}

export interface Result {
  ok: boolean
  error?: string | null
}

async function post<T>(url: string, body: unknown): Promise<T> {
  const response = await fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
  return (await response.json()) as T
}

export async function getContent(gameId: string): Promise<ContentList> {
  return (await (await fetch(`/api/Content/list?id=${encodeURIComponent(gameId)}`)).json()) as ContentList
}

/** The system's file dialog: the chosen package, or null. */
export async function pickPackage(): Promise<string | null> {
  return (await post<{ path?: string | null }>('/api/Content/pick', {})).path ?? null
}

export function install(gameId: string, path: string): Promise<Result> {
  return post<Result>('/api/Content/install', { id: gameId, path })
}

export function remove(gameId: string, contentId: string): Promise<Result> {
  return post<Result>('/api/Content/remove', { id: gameId, contentId })
}

export function cancel(gameId: string): Promise<Result> {
  return post<Result>('/api/Content/cancel', { id: gameId })
}

export async function getJob(gameId: string): Promise<Job | null> {
  const response = await fetch(`/api/Content/job?id=${encodeURIComponent(gameId)}`)
  const text = await response.text()
  return text && text !== 'null' ? (JSON.parse(text) as Job) : null
}

/** Polls the game's install until it ends; `onUpdate` sees every state. The last state, or null when there is none. */
export async function followJob(gameId: string, onUpdate: (job: Job) => void, everyMs = 500): Promise<Job | null> {
  for (;;) {
    const job = await getJob(gameId)
    if (!job) return null
    onUpdate(job)
    if (job.status !== 'running') return job
    await new Promise(resolve => setTimeout(resolve, everyMs))
  }
}

/** "1.2 GB" / "350 MB" in the current language. */
export function sizeText(bytes: number): string {
  const gigabytes = bytes >= 2 ** 30
  return formatNumber(gigabytes ? bytes / 2 ** 30 : Math.max(1, Math.round(bytes / 2 ** 20)), {
    style: 'unit',
    unit: gigabytes ? 'gigabyte' : 'megabyte',
    unitDisplay: 'short',
    maximumFractionDigits: gigabytes ? 1 : 0,
  })
}
