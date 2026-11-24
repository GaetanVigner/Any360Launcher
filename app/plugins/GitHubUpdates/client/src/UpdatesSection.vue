<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { UpdateTimeline, type Game, type Release } from '@any360/ui'
import { t } from './i18n'

const props = defineProps<{ game: Game }>()
const releases = ref<Release[] | null>(null)

watch(() => props.game.id, async id => {
  releases.value = null
  try {
    releases.value = (await (await fetch(`/api/GitHubUpdates/releases?id=${encodeURIComponent(id)}`)).json()) as Release[]
  } catch {
    releases.value = []
  }
}, { immediate: true })

/** The empty message around the repository's name: the text before and after {repo}. */
const noRelease = computed(() => t('githubupdates.noRelease').split('{repo}'))
</script>

<template>
  <section class="flex flex-col gap-3">
    <h2 class="text-sm font-semibold uppercase tracking-wider text-base-content/70">{{ t('githubupdates.title') }}</h2>
    <div class="card bg-base-200">
      <div class="card-body">
        <div v-if="releases === null" class="flex flex-col gap-3">
          <div v-for="i in 3" :key="i" class="skeleton h-12 w-full" />
        </div>
        <UpdateTimeline v-else-if="releases.length" :releases="releases" />
        <p v-else class="text-sm text-base-content/60">
          {{ noRelease[0] }}<span class="font-mono">{{ game.repo ?? t('githubupdates.gameRepository') }}</span>{{ noRelease[1] }}
        </p>
      </div>
    </div>
  </section>
</template>
