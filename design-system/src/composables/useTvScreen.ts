import { onBeforeUnmount, onMounted } from 'vue'

/** The hash of every TV screen's route: Big Picture and the screens it opens (controls, store…). */
export const TV_ROUTE = '#/bigpicture'

type KeyboardLock = { lock?: (keys?: string[]) => Promise<void>; unlock?: () => void }

/**
 * A TV screen (Big Picture and the full-screen pages it opens): while it is
 * shown, html carries `any360-tv` (the UI scales with the screen through the
 * root font size, see any360.css) and the window is full screen. Moving
 * between TV screens keeps it full screen; leaving them for the desktop
 * layout restores the window.
 *
 * The window itself goes full screen, through the desktop shell (NetVue's
 * /__netvue/window/fullscreen): no user gesture needed, and Escape — which
 * Steam sends for B — stays the screens' "back" key. The page's own
 * Fullscreen API is only for a plain browser (npm run dev): WebKitGTK keeps
 * Escape for itself there, leaves full screen with it, and refuses to take it
 * back, Escape not being a user gesture.
 */
export function useTvScreen() {
  const restore = () => {
    if (!byWindow && !document.fullscreenElement && document.hasFocus() && location.hash.startsWith(TV_ROUTE)) {
      void enterFullscreen()
    }
  }
  onMounted(() => {
    document.documentElement.classList.add('any360-tv')
    void enterFullscreen()
    document.addEventListener('fullscreenchange', restore)
    window.addEventListener('keyup', restore)
    window.addEventListener('pointerup', restore)
  })
  onBeforeUnmount(() => {
    document.removeEventListener('fullscreenchange', restore)
    window.removeEventListener('keyup', restore)
    window.removeEventListener('pointerup', restore)
    document.documentElement.classList.remove('any360-tv')
    // After the route change: is the next screen a TV screen too?
    window.setTimeout(() => {
      if (!location.hash.startsWith(TV_ROUTE)) {
        void leaveFullscreen()
      }
    })
  })
}

/** The desktop shell made the window full screen: nothing in the page can lose it. */
let byWindow = false

/** Asks the desktop shell for the window's full screen; false outside it (a plain browser, an older shell). */
async function windowFullscreen(on: boolean): Promise<boolean> {
  try {
    return (await fetch(`/__netvue/window/fullscreen/${on ? 'on' : 'off'}`, { method: 'POST' })).status === 204
  } catch {
    return false
  }
}

export async function enterFullscreen(): Promise<boolean> {
  if (byWindow || document.fullscreenElement) {
    return true
  }
  byWindow = await windowFullscreen(true)
  if (byWindow) {
    return true
  }
  try {
    await document.documentElement.requestFullscreen?.()
  } catch {
    return false
  }
  try {
    await (navigator as Navigator & { keyboard?: KeyboardLock }).keyboard?.lock?.(['Escape'])
  } catch {
    // Escape then also leaves full screen: the screens still work.
  }
  return !!document.fullscreenElement
}

export async function leaveFullscreen(): Promise<void> {
  ;(navigator as Navigator & { keyboard?: KeyboardLock }).keyboard?.unlock?.()
  if (byWindow) {
    byWindow = false
    await windowFullscreen(false)
  }
  if (document.fullscreenElement) {
    await document.exitFullscreen().catch(() => undefined)
  }
}
