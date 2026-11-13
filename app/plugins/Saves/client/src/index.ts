import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import SavesSection from './SavesSection.vue'
import SavesOptions from './SavesOptions.vue'

/** Saves: a game page's "Sauvegardes" section, and the sync folder in Options › Interface. */
export default function register(host: PluginHost): void {
  host.registerExtension('launcher.game-sections', SavesSection, 20)
  host.registerExtension('launcher.options.interface', SavesOptions)
}
