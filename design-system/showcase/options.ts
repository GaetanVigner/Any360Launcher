import { reactive } from 'vue'

/**
 * Showcase stand-in for the launcher's options store: one set of global
 * values, and per game only the values that game overrides. What a game
 * actually uses is its override if any, else the global value — the rule the
 * launcher will apply when it starts an Any360 game.
 */
export interface VideoOptions {
  scale: number
  msaa: '1' | '2' | '4'
  fpsLimit: '30' | '60' | '120' | '0'
  vsync: boolean
}

export interface GlobalOptions {
  video: VideoOptions
  controlsProfile: 'default' | 'custom'
  language: string
  bigPictureWithGamepad: boolean
  launchAtStartup: boolean
  reduceMotion: boolean
}

export const globalOptions = reactive<GlobalOptions>({
  video: { scale: 2, msaa: '4', fpsLimit: '60', vsync: true },
  controlsProfile: 'default',
  language: 'fr',
  bigPictureWithGamepad: true,
  launchAtStartup: false,
  reduceMotion: false,
})

export interface GameOverrides {
  video: Partial<VideoOptions>
  controlsProfile?: GlobalOptions['controlsProfile']
  any360Version: string
  launchArguments: string
}

const overrides = reactive<Record<string, GameOverrides>>({
  // Crackdown starts with two overridden values, so the per-game state shows.
  crackdown: { video: { scale: 1, fpsLimit: '30' }, any360Version: 'latest', launchArguments: '' },
})

export function overridesFor(gameId: string): GameOverrides {
  return (overrides[gameId] ??= { video: {}, any360Version: 'latest', launchArguments: '' })
}
