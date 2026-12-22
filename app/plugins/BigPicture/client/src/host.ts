import type { Component } from 'vue'
import type { PluginHost } from '@GaetanVigner/plugin-sdk'

let host: PluginHost | null = null

/** Kept by register(): the view asks it for other modules' extensions once they have all registered. */
export function keepHost(value: PluginHost) {
  host = value
}

/** Modules' notices ('launcher.notices', LauncherUpdate) for Big Picture's header. */
export function notices(): readonly Component[] {
  return host?.getExtensions('launcher.notices') ?? []
}
