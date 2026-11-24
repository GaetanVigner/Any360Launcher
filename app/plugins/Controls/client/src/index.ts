import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import ControlsOptions from './ControlsOptions.vue'
import ControlsScreen from './ControlsScreen.vue'

/**
 * Controls: the remap page (Options › Contrôles, global or per game; full screen in Big Picture). Its layouts are
 * the "inputBindings" option, which the module's server side writes to the file Any360 reads at launch.
 */
export default function register(host: PluginHost): void {
  host.registerExtension('launcher.options.controls', ControlsOptions)
  host.addRoute({ path: '/bigpicture/controls', name: 'controls', component: ControlsScreen, meta: { fullscreen: true } })
}
