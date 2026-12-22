import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import { getEnvironment, getOptions } from '@any360/launcher'
import BigPictureView from './BigPictureView.vue'
import BigPictureButton from './BigPictureButton.vue'
import BigPictureOptions from './BigPictureOptions.vue'
import { keepHost } from './host'

/**
 * Big Picture: the controller / TV mode — a full-screen route, its button in
 * the title bar, and Interface options: open it when a controller connects,
 * and at start-up on a Steam Deck or in Steam's game mode.
 */
export default function register(host: PluginHost): void {
  keepHost(host)
  host.addRoute({ path: '/bigpicture', name: 'bigpicture', component: BigPictureView, meta: { fullscreen: true } })
  host.registerExtension('launcher.navbar-actions', BigPictureButton, 10)
  host.registerExtension('launcher.options.interface', BigPictureOptions)

  void openOnTv()

  window.addEventListener('gamepadconnected', async () => {
    const options = await getOptions()
    if (options.global.bigPictureWithGamepad !== 'false' && !location.hash.startsWith('#/bigpicture')) {
      location.hash = '#/bigpicture'
    }
  })
}

/** On a Steam Deck / in Steam's game mode, start in Big Picture (option bigPictureOnTv, on by default). */
export async function openOnTv(): Promise<boolean> {
  const environment = await getEnvironment()
  if (!environment?.tv || location.hash.startsWith('#/bigpicture')) {
    return false
  }

  try {
    if ((await getOptions()).global.bigPictureOnTv === 'false') {
      return false
    }
  } catch {
    // Options unreachable: the default applies (on).
  }

  location.hash = '#/bigpicture'
  return true
}
