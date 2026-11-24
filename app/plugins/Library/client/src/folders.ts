import { refresh } from '@any360/launcher'
import { t } from './i18n'

/** The Library module's API (/api/Library/folders): the folders the user added. */

export interface LibraryFolder {
  path: string
  exists: boolean
  /** Titles of the games found there. */
  games: string[]
}

export interface FolderResult {
  ok: boolean
  error?: string | null
  games: string[]
}

const base = '/api/Library/folders'

export async function getFolders(): Promise<LibraryFolder[]> {
  return (await (await fetch(base)).json()) as LibraryFolder[]
}

async function post(url: string, path: string): Promise<FolderResult> {
  try {
    const response = await fetch(url, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ path }),
    })
    return (await response.json()) as FolderResult
  } catch (e) {
    return { ok: false, error: t('library.unreachable', { error: (e as Error).message }), games: [] }
  }
}

/** Adds a game's folder, a folder of games or a manifest; the game list follows. */
export async function addFolder(path: string): Promise<FolderResult> {
  const result = await post(base, path)
  if (result.ok) {
    await refresh()
  }
  return result
}

export async function removeFolder(path: string): Promise<FolderResult> {
  const result = await post(`${base}/remove`, path)
  if (result.ok) {
    await refresh()
  }
  return result
}
