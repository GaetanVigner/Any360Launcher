<script setup lang="ts">
import { computed } from 'vue'
import { Download } from 'lucide-vue-next'
import { install, openRelease, update } from './store'
import { t } from './i18n'

/**
 * The update notice ('launcher.notices'): under the title bar, or in Big
 * Picture's header (tv), where its buttons join the controller navigation
 * (data-nav). Shown while an update is available or installing, until
 * "Later" for this session.
 */
defineProps<{ tv?: boolean }>()

const state = computed(() => update.state)
const busy = computed(() => state.value?.status === 'downloading' || state.value?.status === 'installing')
const shown = computed(() => !!state.value?.latest && (busy.value || (state.value.status === 'available' && !update.dismissed)))
const message = computed(() => {
  const s = state.value!
  if (s.status === 'downloading') return t('launcherupdate.notice.downloading', { version: s.latest!, percent: s.progress })
  if (s.status === 'installing') return t('launcherupdate.notice.installing', { version: s.latest! })
  return t('launcherupdate.notice.available', { version: s.latest! })
})
</script>

<template>
  <div v-if="shown" role="status" class="alert alert-info alert-soft" :class="tv ? 'mx-10 mb-3' : 'mx-4 mt-3'" data-update-notice>
    <Download class="size-5 shrink-0" aria-hidden="true" />
    <div class="flex min-w-0 flex-1 flex-col gap-1">
      <span>{{ message }}</span>
      <progress v-if="busy" class="progress progress-info w-full" :value="state!.progress" max="100" />
      <span v-else-if="state!.error" class="text-sm opacity-80">{{ t(`launcherupdate.errors.${state!.error}`) }}</span>
    </div>
    <div v-if="!busy" class="flex gap-2">
      <button v-if="state!.canInstall" type="button" data-nav class="btn btn-primary btn-sm" @click="install()">
        {{ t('launcherupdate.notice.install') }}
      </button>
      <button v-else type="button" data-nav class="btn btn-primary btn-sm" @click="openRelease()">
        {{ t('launcherupdate.notice.release') }}
      </button>
      <button type="button" data-nav class="btn btn-ghost btn-sm" @click="update.dismissed = true">
        {{ t('launcherupdate.notice.later') }}
      </button>
    </div>
  </div>
</template>
