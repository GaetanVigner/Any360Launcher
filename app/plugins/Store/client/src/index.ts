import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import { registerSection } from '@any360/launcher'
import StoreView from './StoreView.vue'
import { t } from './i18n'

/** Store: the "Magasin" tab — the catalog of Any360 ports, download, activate with the disc. */
export default function register(host: PluginHost): void {
  host.addRoute({ path: '/store', name: 'store', component: StoreView })
  // A getter, so the title bar's tab follows the language.
  registerSection({ id: 'store', get label() { return t('store.tab') }, to: '/store', order: 10 })
}
