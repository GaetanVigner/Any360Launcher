<script setup lang="ts">
import { t } from '../i18n'
import { watchEffect } from 'vue'
import { useRouter } from 'vue-router'
import { GameCapsule, type Game } from '@any360/ui'
import { games, status } from '../launcher'

/**
 * The core's home — what a launcher without the Library module shows. One
 * game (the standalone launcher): go straight to its page. Several bundled
 * games: a plain row of them. The Library module replaces this screen.
 */
const router = useRouter()
const open = (game: Game) => router.push({ name: 'game', params: { id: game.id } })

watchEffect(() => {
  if (!status.loading && games.value.length === 1) {
    router.replace({ name: 'game', params: { id: games.value[0]!.id } })
  }
})
</script>

<template>
  <main class="h-full overflow-y-auto p-8">
    <div v-if="status.error" role="alert" class="alert alert-error alert-soft">{{ status.error }}</div>
    <div v-else-if="!status.loading && games.length === 0" class="hero mt-16">
      <div class="hero-content text-center">
        <p class="text-base-content/70">{{ t('launcher.noBundledGame') }}</p>
      </div>
    </div>
    <div v-else class="grid grid-cols-[repeat(auto-fill,minmax(10rem,1fr))] gap-6">
      <GameCapsule v-for="game in games" :key="game.id" :game="game" @open="open" />
    </div>
  </main>
</template>
