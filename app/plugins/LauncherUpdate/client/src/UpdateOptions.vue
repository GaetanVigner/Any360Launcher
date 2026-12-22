<script setup lang="ts">
import { computed, onMounted } from 'vue'
import { OptionRow } from '@any360/ui'
import { setOption } from '@any360/launcher'
import { check, install, openRelease, refresh, update } from './store'
import { t } from './i18n'

/**
 * Options › Interface: the launcher's version and its updates — check at
 * start-up (option launcherUpdateCheck, on by default), check now, install.
 * Flatpak and .deb: the release page and the command that installs the package.
 */
onMounted(() => void refresh())

const state = computed(() => update.state)
const busy = computed(() => ['checking', 'downloading', 'installing'].includes(state.value?.status ?? ''))
const status = computed(() => {
  const s = state.value
  if (!s) return ''
  switch (s.status) {
    case 'checking': return t('launcherupdate.options.checking')
    case 'upToDate': return t('launcherupdate.options.upToDate')
    case 'available': return t('launcherupdate.options.available', { version: s.latest ?? '' })
    case 'downloading': return t('launcherupdate.notice.downloading', { version: s.latest ?? '', percent: s.progress })
    case 'installing': return t('launcherupdate.notice.installing', { version: s.latest ?? '' })
    case 'offline': return t('launcherupdate.options.offline')
    default: return ''
  }
})

async function toggle(value: boolean) {
  if (update.state) update.state.autoCheck = value
  await setOption(undefined, 'launcherUpdateCheck', String(value))
}
</script>

<template>
  <template v-if="state">
    <OptionRow :label="t('launcherupdate.options.autoCheck.label')" :description="t('launcherupdate.options.autoCheck.description')">
      <input type="checkbox" class="toggle toggle-primary" data-nav :checked="state.autoCheck" @change="toggle(($event.target as HTMLInputElement).checked)" />
    </OptionRow>
    <OptionRow :label="t('launcherupdate.options.version', { version: state.current })" :description="t(`launcherupdate.kind.${state.kind}`)">
      <div class="flex flex-col items-end gap-2" data-update-options>
        <div class="flex items-center gap-2">
          <span v-if="status" class="text-sm text-base-content/70" data-update-status>{{ status }}</span>
          <button v-if="state.status === 'available' && state.canInstall" type="button" data-nav class="btn btn-primary btn-sm" @click="install()">
            {{ t('launcherupdate.notice.install') }}
          </button>
          <button v-else-if="state.status === 'available'" type="button" data-nav class="btn btn-primary btn-sm" @click="openRelease()">
            {{ t('launcherupdate.notice.release') }}
          </button>
          <button type="button" data-nav class="btn btn-sm" :disabled="busy" @click="check()">
            <span v-if="state.status === 'checking'" class="loading loading-spinner loading-xs" aria-hidden="true" />
            {{ t('launcherupdate.options.check') }}
          </button>
        </div>
        <progress v-if="state.status === 'downloading'" class="progress progress-primary w-48" :value="state.progress" max="100" />
        <code v-if="state.status === 'available' && state.command" class="rounded bg-base-300 px-2 py-1 text-xs" data-update-command>{{ state.command }}</code>
        <span v-if="state.error" role="alert" class="text-sm text-error" data-update-error>{{ t(`launcherupdate.errors.${state.error}`) }}</span>
      </div>
    </OptionRow>
  </template>
</template>
