import { reactive } from 'vue'

/** The module's state, as GET /api/LauncherUpdate/state answers it (LauncherUpdater.cs, UpdateState). */
export interface UpdateState {
  current: string
  kind: 'installer' | 'appimage' | 'flatpak' | 'deb' | 'manual'
  status: 'idle' | 'checking' | 'upToDate' | 'available' | 'downloading' | 'installing' | 'offline' | 'error'
  latest: string | null
  releaseUrl: string | null
  asset: string | null
  command: string | null
  progress: number
  error: string | null
  checkedAt: string | null
  autoCheck: boolean
  canInstall: boolean
}

const api = '/api/LauncherUpdate'

/** Shared by the notice and Options › Interface: one state, one poll. */
export const update = reactive({
  state: null as UpdateState | null,
  /** The notice was closed ("Later") for this session. */
  dismissed: false,
})

let poll: number | undefined

function keep(state: UpdateState) {
  update.state = state
  window.clearTimeout(poll)
  if (state.status === 'downloading' || state.status === 'installing') {
    poll = window.setTimeout(() => void refresh(), 500)
  }
  return state
}

async function call(path: string, body?: unknown): Promise<UpdateState | null> {
  try {
    const response = await fetch(`${api}/${path}`, body === undefined
      ? undefined
      : { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
    return response.ok ? keep((await response.json()) as UpdateState) : null
  } catch {
    return null
  }
}

export const refresh = () => call('state')

/** Looks for a newer release. auto: the start-up check (the server applies the option and the throttle). */
export const check = (auto = false) => call('check', { auto })

/** Downloads, checks and installs it; the launcher restarts by itself. */
export const install = () => call('install', {})

/** The release page in the system's browser. */
export async function openRelease(): Promise<void> {
  try {
    await fetch(`${api}/open`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: '{}' })
  } catch {
    // Nothing to tell: the button stays.
  }
}

/** For tests. */
export function resetUpdate() {
  window.clearTimeout(poll)
  update.state = null
  update.dismissed = false
}
