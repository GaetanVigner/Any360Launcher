<script setup lang="ts">
import { t } from '../i18n'
import { Cloud, HardDrive } from 'lucide-vue-next'
import type { SaveProvider, SaveProviderId } from '../types'

/**
 * Where saves live: local by default, or the cloud of the platform the
 * launcher runs on, which then stores one aggregated save for every game.
 */
defineProps<{ providers: SaveProvider[] }>()
const selected = defineModel<SaveProviderId>({ required: true })
</script>

<template>
  <fieldset class="fieldset gap-2">
    <legend class="fieldset-legend">{{ t('ui.saves.storage') }}</legend>
    <label
      v-for="provider in providers"
      :key="provider.id"
      class="flex cursor-pointer items-center gap-4 rounded-box border border-base-content/5 bg-base-200 p-4"
      :class="{ 'cursor-not-allowed opacity-50': !provider.available, 'border-primary': selected === provider.id }"
    >
      <input
        v-model="selected"
        type="radio"
        name="save-provider"
        class="radio radio-primary"
        :value="provider.id"
        :disabled="!provider.available"
        data-nav
      />
      <HardDrive v-if="provider.id === 'local'" class="size-6 text-base-content/70" aria-hidden="true" />
      <Cloud v-else class="size-6 text-base-content/70" aria-hidden="true" />
      <div class="flex-1">
        <p class="font-medium">{{ provider.name }}</p>
        <p class="text-xs text-base-content/60">{{ provider.description }}</p>
      </div>
      <span v-if="!provider.available" class="badge badge-ghost badge-sm">{{ t('ui.saves.unavailable') }}</span>
      <span v-else-if="provider.lastSync" class="badge badge-success badge-soft badge-sm">{{ t('ui.saves.synced', { when: provider.lastSync }) }}</span>
    </label>
  </fieldset>
</template>
