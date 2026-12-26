import { reactive, ref } from 'vue'
import type { Game } from '@any360/ui'
import { DEFAULT_LOCALE, formatNumber, locale, LOCALES, relativeDate, type Locale } from '@any360/ui'
import { t } from './i18n'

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
 *   registerExtension('launcher.notices', …)         persistent notices under the title bar and in Big Picture (prop tv)
 *   registerExtension('launcher.options.controls', …)  Options › Contrôles (prop `game`; the tab shows only when filled)
 * and from here: registerSection() for the title bar's tabs.
 */

type ApiGame = Omit<Game, 'lastPlayed' | 'coverUrl' | 'heroUrl'> & { lastPlayed?: string | null; coverUrl?: string | null; heroUrl?: string | null }

export interface LauncherSection {
  id: string
  label: string
  /** Router path the tab opens. */
  to: string
  /** Its Big Picture screen (a full-screen route under /bigpicture), shown as a button in Big Picture's header. */
  tv?: string
  order?: number
}

export interface GameOptions {
  global: Record<string, string>
  overrides: Record<string, string>
  arguments: string[]
  /** The game's supported features (fpsOverlay, fsr, gameLanguage, content, guestMsaaOneSample, frameRate); absent or null: every one. */
  features?: string[] | null
}

export const games = ref<Game[]>([])
export const status = reactive({ loading: true, error: null as string | null })
export const sections = reactive<LauncherSection[]>([])

const shell = {
  openOptions: (_game?: Game, _category?: string) => {},
  notify: (_message: string, _kind?: 'success' | 'error' | 'info') => {},
}

/** Called once by the core app to plug in its options window and toasts. */
export function connectShell(handlers: typeof shell) {
  Object.assign(shell, handlers)
}

/** Opens the options window: a game's, or the launcher's; `category` (video, controls…): inside that one. */
export function openOptions(game?: Game, category?: string) {
  shell.openOptions(game, category)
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

/** "3 days ago", "yesterday"… from an ISO date, in the launcher's language (the design system's). */
export { relativeDate }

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
  notify(result.started ? t('launcher.started', { title: game.title }) : (result.error ?? t('launcher.launchFailed')), result.started ? 'success' : 'error')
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
  /** The launcher's language (its option, else the system's, else English) and the system's alone. */
  locale?: Locale
  systemLocale?: Locale
  /** The launcher's version (major.minor.patch). */
  version?: string
}

/** Renders the page in the language the core decided (Localization.cs); English when the core cannot say. */
export async function applyLanguage(): Promise<void> {
  const environment = await getEnvironment()
  locale.value = LOCALES.some(l => l.code === environment?.locale) ? environment!.locale! : DEFAULT_LOCALE
  document.documentElement.lang = locale.value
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

/** A long task the core or a module runs for a game (disc activation, download), as the client polls it. */
export interface Job {
  titleId: string
  kind: 'install' | 'activate'
  phase: string
  done: number
  total: number
  status: 'running' | 'done' | 'error' | 'cancelled'
  message?: string | null
}

/** "Copying — 1.0 GB / 6.0 GB", or just the phase when the size is unknown (the phase comes localized from the core). */
export function jobText(job: Job): string {
  if (job.total <= 0) {
    return job.phase
  }
  const unit = job.total >= 2 ** 30 ? 'gigabyte' : 'megabyte'
  const size = (bytes: number) => formatNumber(unit === 'gigabyte' ? bytes / 2 ** 30 : Math.round(bytes / 2 ** 20),
    { style: 'unit', unit, unitDisplay: 'short', minimumFractionDigits: unit === 'gigabyte' ? 1 : 0, maximumFractionDigits: unit === 'gigabyte' ? 1 : 0 })
  return `${job.phase} — ${size(job.done)} / ${size(job.total)}`
}

export function jobPercent(job: Job): number | undefined {
  return job.total > 0 ? Math.min(100, Math.round((job.done / job.total) * 100)) : undefined
}

/** The core's disc activations by game id, while they run and once they ended. */
export const activations = reactive<Record<string, Job>>({})

async function post<T>(url: string, body: unknown): Promise<T> {
  const response = await fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
  return (await response.json()) as T
}

/**
 * Activates a "needs-disc" game: the system's file dialog for its disc image,
 * then the copy, followed until it ends. False when cancelled or refused.
 */
export async function activate(game: Game): Promise<boolean> {
  const { path } = await post<{ path?: string | null }>('/api/launcher/pick', {})
  if (!path) {
    return false
  }

  return activateFrom(game, path)
}

/** Same with a path already known (an extracted disc folder, a path typed by the user). */
export async function activateFrom(game: Game, path: string): Promise<boolean> {
  const result = await post<{ started: boolean; error?: string | null }>('/api/launcher/activate', { id: game.id, path })
  if (!result.started) {
    notify(result.error ?? 'Activation impossible.', 'error')
    return false
  }

  return (await followActivation(game.id))?.status === 'done'
}

/** Polls a game's activation until it ends; tells the user and reloads the games. */
export async function followActivation(id: string, everyMs = 1000): Promise<Job | undefined> {
  for (;;) {
    const job = ((await (await fetch('/api/launcher/jobs')).json()) as Job[]).find(j => j.titleId === id)
    if (!job) {
      delete activations[id]
      return undefined
    }

    activations[id] = job
    if (job.status !== 'running') {
      notify(job.message ?? (job.status === 'done' ? t('launcher.activated') : t('launcher.activationStopped')), job.status === 'done' ? 'success' : 'error')
      await refresh()
      return job
    }

    await new Promise(resolve => window.setTimeout(resolve, everyMs))
  }
}

export async function cancelActivation(id: string) {
  await post('/api/launcher/cancel', { id })
}
