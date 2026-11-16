import type { Achievement } from '@any360/ui'
import { relativeDate } from '@any360/launcher'

/** The Achievements module's API (/api/Achievements/list). */

export interface AchievementItem {
  id: number
  name: string
  description: string
  gamerscore: number
  secret: boolean
  iconUrl?: string | null
  /** ISO date; "" when unlocked without a known date; absent when locked. */
  unlockedAt?: string | null
}

export interface AchievementSummary {
  items: AchievementItem[]
  unlocked: number
  total: number
  gamerscore: number
  gamerscoreTotal: number
  unlocksFile?: string | null
}

export async function getAchievements(gameId: string): Promise<AchievementSummary> {
  return (await (await fetch(`/api/Achievements/list?id=${encodeURIComponent(gameId)}`)).json()) as AchievementSummary
}

export type Filter = 'all' | 'unlocked' | 'locked'

/** As the design system's list shows them: unlocked ones with their date ("hier", "il y a 3 jours"). */
export function toAchievements(items: AchievementItem[], filter: Filter = 'all'): Achievement[] {
  return items
    .filter(i => filter === 'all' || (filter === 'unlocked') === (i.unlockedAt != null))
    .map(i => ({
      id: String(i.id),
      name: i.name,
      description: i.description,
      hidden: i.secret,
      icon: i.iconUrl ?? undefined,
      gamerscore: i.gamerscore,
      unlockedAt: i.unlockedAt == null ? undefined : relativeDate(i.unlockedAt) ?? 'Débloqué',
    }))
}
