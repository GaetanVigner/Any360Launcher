import type { Job } from '@any360/launcher'
import type { ReleaseState } from '@any360/ui'
import { t } from './i18n'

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
  /** The catalog's "state": how far the port is (absent in an older catalog). */
  releaseState?: ReleaseState | null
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

/** Downloads the port, into `folder` for a new install (it becomes the default). */
export const install = (id: string, folder?: string) => post<StoreResult>('install', { id, folder })
/** Activates with the disc; with `folder`, the downloaded port moves there first. */
export const activate = (id: string, path: string, folder?: string) => post<StoreResult>('activate', { id, path, folder })
export const cancel = (id: string) => post<StoreResult>('cancel', { id })

/** The system's file dialog for a disc image: the chosen path, or null. */
export async function pickDisc(): Promise<string | null> {
  return (await post<{ path?: string | null }>('pick', {})).path ?? null
}

/** What a title's state means, and the next step: its badge text (in the current language) and style. */
const stateKeys: Record<TitleState, { key: string; kind: string }> = {
  available: { key: 'available', kind: 'badge-ghost' },
  'needs-build': { key: 'needsBuild', kind: 'badge-ghost' },
  'needs-disc': { key: 'needsDisc', kind: 'badge-warning badge-soft' },
  installed: { key: 'installed', kind: 'badge-success badge-soft' },
}

export function stateLabel(state: TitleState): { badge: string; kind: string } {
  const { key, kind } = stateKeys[state]
  return { badge: t(`store.state.${key}`), kind }
}

/** An install folder (GameFolders on the server): next to the launcher, Any360's own, or one the player created. */
export interface InstallFolder {
  path: string
  kind: 'launcher' | 'any360' | 'user'
  isDefault: boolean
  exists: boolean
  freeBytes?: number | null
  games: string[]
}

export interface FoldersResult {
  ok: boolean
  error?: string | null
  folder?: string | null
  folders: InstallFolder[]
}

export async function getFolders(): Promise<InstallFolder[]> {
  return (await (await fetch(`${base}/folders`)).json()) as InstallFolder[]
}

/** The system's folder dialog, then the folder added (an Any360Library folder inside a non-empty one). */
export const addFolder = () => post<FoldersResult>('folders/add', {})
export const removeFolder = (path: string) => post<FoldersResult>('folders/remove', { path })
