import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import ScreenshotsSection from './ScreenshotsSection.vue'

/** Screenshots: a game page's "Captures d'écran" section, the player's screenshots of that game. */
export default function register(host: PluginHost): void {
  host.registerExtension('launcher.game-sections', ScreenshotsSection, 6)
}
