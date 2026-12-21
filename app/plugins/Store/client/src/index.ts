import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import { registerSection } from '@any360/launcher'
import StoreView from './StoreView.vue'
import StoreScreen from './StoreScreen.vue'
import { t } from './i18n'

/** Store: the "Magasin" tab — the catalog of Any360 ports, download, activate with the disc — and its Big Picture screen. */
export default function register(host: PluginHost): void {
  host.addRoute({ path: '/store', name: 'store', component: StoreView })
  host.addRoute({ path: '/bigpicture/store', name: 'store-tv', component: StoreScreen, meta: { fullscreen: true } })
  // A getter, so the title bar's tab (and Big Picture's button) follows the language.
  registerSection({ id: 'store', get label() { return t('store.tab') }, to: '/store', tv: '/bigpicture/store', order: 10 })
}
