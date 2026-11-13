<script setup lang="ts">
import { computed } from 'vue'
import { getExtensions, resolveComponent } from '@GaetanVigner/client'
import { GameHero } from '@any360/ui'
import { games, launch, openOptions, status } from '../launcher'

/**
 * A game page — the core's one essential screen: the game, Jouer, and its
 * options. Everything else is contributed by modules:
 *   GameSidebar (override)              the list beside it (Library)
 *   launcher.game-sections (extension)  sections under the hero (GitHubUpdates…)
 * Playtime and achievements show in the hero when a module provides them.
 */
const props = defineProps<{ id: string }>()

const game = computed(() => games.value.find(g => g.id === props.id))
const sidebar = resolveComponent('GameSidebar', null as never)
const sections = getExtensions('launcher.game-sections')
</script>

<template>
  <div class="flex h-full">
    <component :is="sidebar" v-if="sidebar" :selected-id="id" />

    <main v-if="game" class="flex-1 overflow-y-auto">
      <GameHero :game="game" @play="launch(game)" @settings="openOptions(game)" />
      <div v-if="sections.length" class="grid gap-6 p-6 xl:grid-cols-2">
        <component :is="section" v-for="(section, index) in sections" :key="index" :game="game" />
      </div>
    </main>

    <main v-else class="grid flex-1 place-items-center text-base-content/60">
      {{ status.loading ? '' : 'Jeu introuvable.' }}
    </main>
  </div>
</template>
