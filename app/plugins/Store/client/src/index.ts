import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import { registerSection } from '@any360/launcher'
import StoreView from './StoreView.vue'

/** Store: the "Magasin" tab — the catalog of Any360 ports, download, activate with the disc. */
export default function register(host: PluginHost): void {
  host.addRoute({ path: '/store', name: 'store', component: StoreView })
  registerSection({ id: 'store', label: 'Magasin', to: '/store', order: 10 })
}
