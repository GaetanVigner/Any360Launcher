import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import { registerSection } from '@any360/launcher'
import LibraryHome from './LibraryHome.vue'
import GameSidebar from './GameSidebar.vue'

/**
 * Library: turns the launcher into a multi-game library — the grid as home,
 * the game list beside every game page, and the "Bibliothèque" tab.
 */
export default function register(host: PluginHost): void {
  host.overrideComponent('LauncherHome', LibraryHome)
  host.overrideComponent('GameSidebar', GameSidebar)
  registerSection({ id: 'library', label: 'Bibliothèque', to: '/', order: 0 })
}
