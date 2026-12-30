/** What the components display. Shapes follow docs/ROADMAP.md; the launcher's API will return these. */

/** needs-disc: the port is there, the game files must come from the player's disc first (Activer avec le disque). */
export type InstallState = 'installed' | 'update-available' | 'not-installed' | 'needs-disc' | 'running'

/** How far a port is, from the Any360 catalog's "state". */
export type ReleaseState = 'alpha' | 'beta' | 'release'

export interface Game {
  id: string
  title: string
  /** Portrait cover (2:3). Optional: a generated cover is drawn when missing. */
  coverUrl?: string
  /** Wide header (≈ 3.4:1) for the game page / Big Picture hero. */
  heroUrl?: string
  /** The game's own icon, read from the player's disc when it was activated (the title bundle's icons/title.png). */
  iconUrl?: string
  state: InstallState
  /** not-installed: the executable the game names for this system, missing ("" when it names none). */
  missingExecutable?: string
  /**
   * Fields below come from optional launcher modules (Playtime, Achievements…):
   * absent when the module is not in the edition, and the components then
   * show nothing for them.
   */
  /** Total playtime in minutes. */
  playtimeMinutes?: number
  lastPlayed?: string
  achievements?: { unlocked: number; total: number }
  repo?: string
  version?: string
  favorite?: boolean
  /** A port installed from the Any360 catalog: how far it is (its badge). */
  releaseState?: ReleaseState
}

export interface Achievement {
  id: string
  name: string
  description: string
  unlockedAt?: string
  /** 0..1 for progress-based achievements still locked. */
  progress?: number
  hidden?: boolean
  /** Its icon (the game's own artwork); a trophy or a lock is drawn without one. */
  icon?: string
  gamerscore?: number
}

export interface Release {
  version: string
  date: string
  title: string
  notes: string[]
  url?: string
  current?: boolean
}

export interface KeyBinding {
  action: string
  gamepad: string
  keyboard: string[]
}

export type SaveProviderId = 'local' | 'steam' | 'play-games' | 'game-center'

export interface SaveProvider {
  id: SaveProviderId
  name: string
  description: string
  available: boolean
  lastSync?: string
}
