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
 * Full screen is the page's (Fullscreen API): WebView2 and WebKitGTK make the
 * window itself full screen. Without a user gesture (Big Picture opened at
 * start-up or by a controller connecting) the browser may refuse: the window
 * is then left as it is, and Steam's game mode is full screen anyway. Escape
 * stays the screens' "back" key (Keyboard Lock where available) instead of
 * leaving full screen; WebKitGTK leaves it all the same, so a TV screen that
 * lost full screen takes it back, at once or (when the browser wants a
 * gesture) on the next key or click.
 */
export function useTvScreen() {
  const restore = () => {
    if (!document.fullscreenElement && document.hasFocus() && location.hash.startsWith(TV_ROUTE)) {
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

export async function enterFullscreen(): Promise<boolean> {
  if (document.fullscreenElement) {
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
  if (document.fullscreenElement) {
    await document.exitFullscreen().catch(() => undefined)
  }
}
