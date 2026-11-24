<script setup lang="ts">
import { t } from '../i18n'
import { ExternalLink, GitCommitHorizontal } from 'lucide-vue-next'
import type { Release } from '../types'

/**
 * A game's update history — its repository's GitHub releases, newest first —
 * on daisyUI's vertical timeline. The installed version is marked.
 */
defineProps<{ releases: Release[] }>()
</script>

<template>
  <ul class="timeline timeline-vertical timeline-compact timeline-snap-icon">
    <li v-for="(release, index) in releases" :key="release.version">
      <hr v-if="index > 0" class="bg-base-content/10" />
      <div class="timeline-middle">
        <GitCommitHorizontal
          class="size-5"
          :class="release.current ? 'text-primary' : 'text-base-content/40'"
          aria-hidden="true"
        />
      </div>
      <div class="timeline-end mb-6 w-full">
        <div class="flex flex-wrap items-center gap-2">
          <span class="font-semibold">{{ release.version }}</span>
          <span v-if="release.current" class="badge badge-sm badge-primary">{{ t('ui.updates.installed') }}</span>
          <time class="text-xs text-base-content/60">{{ release.date }}</time>
          <a v-if="release.url" :href="release.url" class="link link-hover ml-auto flex items-center gap-1 text-xs text-base-content/60">
            GitHub <ExternalLink class="size-3" aria-hidden="true" />
          </a>
        </div>
        <p class="text-sm font-medium">{{ release.title }}</p>
        <ul class="mt-1 list-inside list-disc text-sm text-base-content/70">
          <li v-for="note in release.notes" :key="note">{{ note }}</li>
        </ul>
      </div>
      <hr v-if="index < releases.length - 1" class="bg-base-content/10" />
    </li>
  </ul>
</template>
