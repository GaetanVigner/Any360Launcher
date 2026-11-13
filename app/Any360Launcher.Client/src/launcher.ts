import { reactive, ref } from 'vue'
import type { Game } from '@any360/ui'

/**
 * @any360/launcher — the launcher core's client API, shared with modules.
 *
 * The core app sets it up; module bundles import it like a package and get
 * the SAME instance (the import map points '@any360/launcher' at a shim
 * reading window.Any360Launcher — see vite.shims.ts). So a module's screen
 * sees the same game list, refreshes it, launches through the core and opens
 * the core's options window, without knowing how any of it works.
 *
 * UI extension points (NetVue's registry, via the PluginHost a module gets):
 *   overrideComponent('LauncherHome', …)        the "/" screen (Library: the grid)
 *   overrideComponent('GameSidebar', …)          beside a game page (Library: the list)
 *   registerExtension('launcher.game-sections', …)   sections of a game page, prop `game`
 *   registerExtension('launcher.navbar-actions', …)  buttons in the title bar
 *   registerExtension('launcher.options.interface', …) rows in Options › Interface
 * and from here: registerSection() for the title bar's tabs.
 */

type ApiGame = Omit<Game, 'lastPlayed' | 'coverUrl' | 'heroUrl'> & { lastPlayed?: string | null; coverUrl?: string | null; heroUrl?: string | null }

export interface LauncherSection {
  id: string
  label: string
  /** Router path the tab opens. */
  to: string
  order?: number
}

export interface GameOptions {
  global: Record<string, string>
  overrides: Record<string, string>
  arguments: string[]
}

export const games = ref<Game[]>([])
export const status = reactive({ loading: true, error: null as string | null })
export const sections = reactive<LauncherSection[]>([])

const shell = {
  openOptions: (_game?: Game) => {},
  notify: (_message: string, _kind?: 'success' | 'error' | 'info') => {},
}

/** Called once by the core app to plug in its options window and toasts. */
export function connectShell(handlers: typeof shell) {
  Object.assign(shell, handlers)
}

export function openOptions(game?: Game) {
  shell.openOptions(game)
}

export function notify(message: string, kind: 'success' | 'error' | 'info' = 'info') {
  shell.notify(message, kind)
}

/** Adds a tab to the title bar (Library: "Bibliothèque"). */
export function registerSection(section: LauncherSection) {
  if (!sections.some(s => s.id === section.id)) {
    sections.push(section)
    sections.sort((a, b) => (a.order ?? 0) - (b.order ?? 0))
  }
}

/** "il y a 3 jours", "hier"… from an ISO date. */
export function relativeDate(iso?: string | null): string | undefined {
  if (!iso) {
    return undefined
  }

  const seconds = (Date.parse(iso) - Date.now()) / 1000
  const format = new Intl.RelativeTimeFormat('fr', { numeric: 'auto' })
  for (const [unit, size] of [['year', 31536000], ['month', 2592000], ['week', 604800], ['day', 86400], ['hour', 3600], ['minute', 60]] as const) {
    if (Math.abs(seconds) >= size) {
      return format.format(Math.round(seconds / size), unit)
    }
  }

  return 'à l’instant'
}

let timer: number | undefined

/** Reloads the game list; repeats every few seconds while a game runs. */
export async function refresh() {
  try {
    const data = (await (await fetch('/api/launcher/games')).json()) as ApiGame[]
    games.value = data.map(g => ({ ...g, lastPlayed: relativeDate(g.lastPlayed), coverUrl: g.coverUrl ?? undefined, heroUrl: g.heroUrl ?? undefined }))
    status.error = null
  } catch (e) {
    status.error = `Jeux indisponibles : ${(e as Error).message}`
  } finally {
    status.loading = false
    window.clearTimeout(timer)
    if (games.value.some(g => g.state === 'running')) {
      timer = window.setTimeout(refresh, 3000)
    }
  }
}

/** Starts a game with its options; tells the user how it went. */
export async function launch(game: Game): Promise<boolean> {
  const response = await fetch('/api/launcher/launch', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ id: game.id }),
  })
  const result = (await response.json()) as { started: boolean; error?: string | null }
  notify(result.started ? `${game.title} est lancé.` : (result.error ?? 'Lancement impossible.'), result.started ? 'success' : 'error')
  await refresh()
  return result.started
}

export interface LauncherEnvironment {
  edition: string
  os: string
  /** Started by the Steam client. */
  steam: boolean
  /** Steam Deck, or Steam's Big Picture / game mode: a controller and a TV-like screen. */
  tv: boolean
}

/** Where the launcher runs (edition, OS, Steam, TV mode). Null when the core cannot be reached. */
export async function getEnvironment(): Promise<LauncherEnvironment | null> {
  try {
    return (await (await fetch('/api/launcher/environment')).json()) as LauncherEnvironment
  } catch {
    return null
  }
}

export async function getOptions(gameId?: string): Promise<GameOptions> {
  const query = gameId ? `?game=${encodeURIComponent(gameId)}` : ''
  return (await (await fetch(`/api/launcher/options${query}`)).json()) as GameOptions
}

/** Sets a global value (no gameId) or a game's override; null goes back to global / removes it. */
export async function setOption(gameId: string | undefined, key: string, value: string | null) {
  await fetch('/api/launcher/options', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ game: gameId ?? null, key, value }),
  })
}
