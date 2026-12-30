<script setup lang="ts">
import { t } from '../i18n'
import { Download, Play, Star } from 'lucide-vue-next'
import type { Game } from '../types'
import { formatPlaytime } from '../format'
import GameCover from './GameCover.vue'
import ReleaseBadge from './ReleaseBadge.vue'

/**
 * A library tile, Steam's "capsule": portrait cover, status on top, title and
 * playtime under it; a catalog port's release state (alpha, beta, release)
 * as an outlined badge at the cover's bottom. One button, so it is a single focus stop for keyboard
 * and gamepad; the focus ring is the theme's accent.
 *
 * With the mouse (desktop), the cover tilts toward the pointer with a sheen —
 * daisyUI's hover-3d: the cover is its first child, the eight empty divs are
 * the hover zones it reads. They sit inside the button, so a click anywhere
 * still opens the game. Big Picture turns it off (hover3d=false): a
 * controller has no pointer, its feedback is the focus scale.
 *
 * tv (Big Picture): the selected card is the one thing on screen that
 * matters, so it is outlined, enlarged and lit, the others dimmed. Based on
 * :focus, not :focus-visible — focus moved by a controller is programmatic,
 * which browsers may not treat as "visible".
 */
withDefaults(defineProps<{ game: Game; size?: 'md' | 'lg'; hover3d?: boolean; tv?: boolean }>(), { size: 'md', hover3d: true, tv: false })
defineEmits<{ open: [game: Game] }>()
</script>

<template>
  <button
    type="button"
    data-nav
    :data-game-id="game.id"
    class="group flex w-full flex-col gap-2 text-left outline-none"
    @click="$emit('open', game)"
  >
    <div class="w-full" :class="{ 'hover-3d': hover3d }">
      <div
        class="relative aspect-[2/3] w-full overflow-hidden rounded-box bg-base-300 shadow-md
               ring-accent ring-offset-2 ring-offset-base-100 group-focus-visible:ring-4"
        :class="tv
          ? 'opacity-70 transition duration-150 group-focus:z-10 group-focus:opacity-100 group-focus:ring-4 group-focus:ring-base-content group-focus:shadow-2xl group-focus:shadow-accent/40 motion-safe:group-focus:scale-110 motion-reduce:transition-none'
          : hover3d ? '' : 'transition motion-safe:group-focus-visible:scale-[1.03] motion-reduce:transition-none'"
      >
        <GameCover :id="game.id" :title="game.title" :src="game.coverUrl" :icon="game.iconUrl" />
        <div class="absolute inset-x-2 top-2 flex justify-between">
          <span v-if="game.state === 'update-available'" class="badge badge-sm badge-primary gap-1">
            <Download class="size-3" aria-hidden="true" /> {{ t('ui.game.update') }}
          </span>
          <span v-else-if="game.state === 'running'" class="badge badge-sm badge-success gap-1">
            <Play class="size-3" aria-hidden="true" /> En cours
          </span>
          <span v-else-if="game.state === 'not-installed'" class="badge badge-sm badge-neutral">{{ t('ui.game.notInstalled') }}</span>
          <span v-else />
          <Star v-if="game.favorite" class="size-4 fill-warning text-warning" :aria-label="t('ui.game.favorite')" />
        </div>
        <ReleaseBadge :state="game.releaseState" size="xs" class="absolute bottom-2 left-2 bg-base-100/80 backdrop-blur-sm" />
      </div>
      <template v-if="hover3d">
        <div v-for="zone in 8" :key="zone" />
      </template>
    </div>
    <div class="px-0.5" :class="tv ? 'opacity-70 transition group-focus:translate-y-2 group-focus:opacity-100' : ''">
      <p class="truncate text-sm font-medium" :class="[size === 'lg' ? 'text-base' : '', tv ? 'group-focus:text-accent' : '']">{{ game.title }}</p>
      <p v-if="game.playtimeMinutes !== undefined" class="text-xs text-base-content/60">
        {{ game.playtimeMinutes ? formatPlaytime(game.playtimeMinutes) : t('ui.game.neverPlayed') }}
      </p>
    </div>
  </button>
</template>
