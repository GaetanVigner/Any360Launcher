import type { PluginHost } from '@GaetanVigner/plugin-sdk'
import AchievementsSection from './AchievementsSection.vue'

/** Achievements: a game page's "Achievements" section, every achievement unlocked or not. */
export default function register(host: PluginHost): void {
  host.registerExtension('launcher.game-sections', AchievementsSection, 5)
}
