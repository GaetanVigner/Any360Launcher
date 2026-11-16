<script setup lang="ts">
import { computed, onMounted } from 'vue'
import { X } from 'lucide-vue-next'
import { getExtensions, resolveComponent } from '@GaetanVigner/client'
import { GameHero } from '@any360/ui'
import { activate, activations, cancelActivation, followActivation, games, jobPercent, jobText, launch, openOptions, status } from '../launcher'

/**
 * A game page — the core's one essential screen: the game, Jouer, and its
 * options. Everything else is contributed by modules:
 *   GameSidebar (override)              the list beside it (Library)
 *   launcher.game-sections (extension)  sections under the hero (GitHubUpdates…)
 * Playtime and achievements show in the hero when a module provides them.
 * A game that needs its disc (the standalone launcher's first start) is
 * activated from here: the disc image, then the copy's progress.
 */
const props = defineProps<{ id: string }>()

const game = computed(() => games.value.find(g => g.id === props.id))
const sidebar = resolveComponent('GameSidebar', null as never)
const sections = getExtensions('launcher.game-sections')
const job = computed(() => activations[props.id])
const running = computed(() => job.value?.status === 'running')

// An activation started before this page opened (or before a reload) is followed again.
onMounted(() => followActivation(props.id))
</script>

<template>
  <div class="flex h-full">
    <component :is="sidebar" v-if="sidebar" :selected-id="id" />

    <main v-if="game" class="flex-1 overflow-y-auto">
      <GameHero :game="game" :busy="running" @play="launch(game)" @settings="openOptions(game)" @activate="activate(game)" />
      <div v-if="game.state === 'not-installed'" role="status" class="mx-6 mt-6 rounded-box border border-base-300 bg-base-200 p-4 text-sm" data-missing>
        <template v-if="game.missingExecutable">
          {{ game.title }} n’est pas installé ici : son exécutable est introuvable
          (<code class="break-all">{{ game.missingExecutable }}</code>).
        </template>
        <template v-else>{{ game.title }} n’a pas de version pour ce système.</template>
      </div>
      <div v-if="game.state === 'needs-disc' || running" class="mx-6 mt-6 rounded-box border border-base-300 bg-base-200 p-4" data-activation>
        <template v-if="running && job">
          <div class="flex items-center gap-3">
            <p class="flex-1 text-sm">{{ jobText(job) }}</p>
            <button type="button" data-nav class="btn btn-ghost btn-sm btn-square" aria-label="Annuler" @click="cancelActivation(id)">
              <X class="size-4" />
            </button>
          </div>
          <progress class="progress progress-primary mt-2 w-full" :value="jobPercent(job)" max="100" />
        </template>
        <template v-else>
          <p class="text-sm">
            Ce portage a besoin des fichiers de votre disque de {{ game.title }}.
            Choisissez son image (.iso) : elle est vérifiée puis copiée à côté du jeu, une seule fois.
          </p>
          <p v-if="job?.status === 'error'" class="mt-2 text-sm text-error">{{ job.message }}</p>
        </template>
      </div>
      <div v-if="sections.length" class="grid gap-6 p-6 xl:grid-cols-2">
        <component :is="section" v-for="(section, index) in sections" :key="index" :game="game" />
      </div>
    </main>

    <main v-else class="grid flex-1 place-items-center text-base-content/60">
      {{ status.loading ? '' : 'Jeu introuvable.' }}
    </main>
  </div>
</template>
