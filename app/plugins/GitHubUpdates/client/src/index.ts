import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import UpdatesSection from './UpdatesSection.vue'

/** GitHubUpdates: a game page's "Mises à jour" section, from its repository's releases. */
export default function register(host: PluginHost): void {
  host.registerExtension('launcher.game-sections', UpdatesSection, 10)
}
