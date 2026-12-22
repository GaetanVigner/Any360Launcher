import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import UpdateNotice from './UpdateNotice.vue'
import UpdateOptions from './UpdateOptions.vue'
import { check } from './store'

/**
 * LauncherUpdate: the launcher updates itself from its GitHub releases. A
 * notice when a newer version is out ('launcher.notices': under the title
 * bar and in Big Picture), its rows in Options › Interface, and the check at
 * start-up (the server skips it when the option is off, offline, or checked
 * a short while ago).
 */
export default function register(host: PluginHost): void {
  host.registerExtension('launcher.notices', UpdateNotice)
  host.registerExtension('launcher.options.interface', UpdateOptions)
  void check(true)
}
