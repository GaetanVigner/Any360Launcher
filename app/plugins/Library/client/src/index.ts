import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import { registerSection } from '@any360/launcher'
import LibraryHome from './LibraryHome.vue'
import GameSidebar from './GameSidebar.vue'
import { t } from './i18n'

/**
 * Library: turns the launcher into a multi-game library — the grid as home,
 * the game list beside every game page, and the "Bibliothèque" tab.
 */
export default function register(host: PluginHost): void {
  host.overrideComponent('LauncherHome', LibraryHome)
  host.overrideComponent('GameSidebar', GameSidebar)
  // A getter, so the title bar's tab follows the language.
  registerSection({ id: 'library', get label() { return t('library.tab') }, to: '/', order: 0 })
}
