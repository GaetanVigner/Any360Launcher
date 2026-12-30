<script setup lang="ts">
import { t } from '../i18n'
import { Clock, Disc3, Download, Info, Play, Settings, Trophy } from 'lucide-vue-next'
import type { Game } from '../types'
import { formatPlaytime, percent } from '../format'
import GameCover from './GameCover.vue'

/**
 * The top of a game page, Steam's arrangement: a wide hero image fading into
 * the page, then one bar with the main action (Jouer / Installer / Mettre à
 * jour / Activer avec le disque) and the facts that matter before playing.
 * `busy` disables the main action (an activation in progress).
 *
 * Installer and Mettre à jour show only when the page handles them (@install,
 * @update: declared as props so their presence is known). Without a handler a
 * missing game says so (disabled "Non installé") and an update leaves Jouer:
 * never a button that does nothing.
 */
const props = defineProps<{ game: Game; busy?: boolean; onInstall?: () => void; onUpdate?: () => void }>()
defineEmits<{ play: []; settings: []; activate: [] }>()
</script>

<template>
  <section class="flex flex-col">
    <div class="relative aspect-[3.4/1] max-h-80 w-full overflow-hidden bg-base-300">
      <GameCover :id="game.id" :title="game.title" :src="game.heroUrl" :icon="game.iconUrl" variant="hero" />
      <div class="absolute inset-0 bg-linear-to-t from-base-100 via-base-100/20 to-transparent" />
      <h1 class="absolute bottom-4 left-6 font-display text-4xl font-bold text-white drop-shadow-lg">{{ game.title }}</h1>
    </div>

    <div class="flex flex-wrap items-center gap-6 bg-base-200 px-6 py-3">
      <button
        v-if="game.state === 'not-installed' && props.onInstall"
        type="button"
        data-nav
        class="btn btn-primary btn-lg gap-2"
        :disabled="busy"
        @click="props.onInstall()"
      ><Download class="size-5" aria-hidden="true" /> {{ t('ui.game.install') }}</button>
      <button
        v-else-if="game.state === 'not-installed'"
        type="button"
        class="btn btn-lg gap-2"
        disabled
      >{{ t('ui.game.notInstalled') }}</button>
      <button
        v-else-if="game.state === 'update-available' && props.onUpdate"
        type="button"
        data-nav
        class="btn btn-primary btn-lg gap-2"
        :disabled="busy"
        @click="props.onUpdate()"
      ><Download class="size-5" aria-hidden="true" /> {{ t('ui.game.updateAction') }}</button>
      <button
        v-else-if="game.state === 'needs-disc'"
        type="button"
        data-nav
        class="btn btn-primary btn-lg gap-2"
        :disabled="busy"
        @click="$emit('activate')"
      ><Disc3 class="size-5" aria-hidden="true" /> {{ t('ui.game.activateDisc') }}</button>
      <button
        v-else
        type="button"
        data-nav
        class="btn btn-primary btn-lg min-w-40 gap-2"
        :disabled="busy || game.state === 'running'"
        @click="$emit('play')"
      >
        <Play class="size-5" aria-hidden="true" />
        {{ game.state === 'running' ? t('ui.game.running') : t('ui.game.play') }}
      </button>

      <div class="stats stats-horizontal bg-transparent">
        <div v-if="game.playtimeMinutes !== undefined" class="stat px-4 py-1">
          <div class="stat-title flex items-center gap-1"><Clock class="size-3.5" aria-hidden="true" /> {{ t('ui.game.playtime') }}</div>
          <div class="stat-value text-lg">{{ formatPlaytime(game.playtimeMinutes ?? 0) }}</div>
          <div class="stat-desc">{{ game.lastPlayed ? t('ui.game.lastSession', { when: game.lastPlayed }) : t('ui.game.neverPlayed') }}</div>
        </div>
        <div v-if="game.achievements" class="stat px-4 py-1">
          <div class="stat-title flex items-center gap-1"><Trophy class="size-3.5" aria-hidden="true" /> {{ t('ui.game.achievements') }}</div>
          <div class="stat-value text-lg">{{ game.achievements?.unlocked ?? 0 }}/{{ game.achievements?.total ?? 0 }}</div>
          <div class="stat-desc">
            <progress
              class="progress progress-primary w-28"
              :value="game.achievements?.unlocked ?? 0"
              :max="game.achievements?.total ?? 0"
              :aria-label="t('ui.game.achievementsPercent', { percent: percent(game.achievements?.unlocked ?? 0, game.achievements?.total ?? 0) })"
            />
          </div>
        </div>
        <!-- Stats contributed by modules. -->
        <slot name="stats" />
      </div>

      <div class="ml-auto flex gap-1">
        <button type="button" data-nav class="btn btn-ghost btn-square" :aria-label="t('ui.game.settings')" @click="$emit('settings')">
          <Settings class="size-5" />
        </button>
        <button type="button" data-nav class="btn btn-ghost btn-square" :aria-label="t('ui.game.info')">
          <Info class="size-5" />
        </button>
      </div>
    </div>
  </section>
</template>
