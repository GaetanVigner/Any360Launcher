import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import ContentSection from './ContentSection.vue'

/** Content: a game page's "Downloadable content" section, the game's add-on packs (Marketplace DLC). */
export default function register(host: PluginHost): void {
  host.registerExtension('launcher.game-sections', ContentSection, 7)
}
