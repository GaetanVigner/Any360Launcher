<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { OptionRow } from '@any360/ui'
import { getOptions, setOption } from '@any360/launcher'
import { t } from './i18n'

/**
 * Options › Interface: the folder every game's saves are synced through (the
 * "meta-save"). Empty = local only. The Steam edition sets it to the folder
 * Steam Auto-Cloud uploads; any synced folder (OneDrive, Syncthing…) works.
 */
const folder = ref('')
onMounted(async () => (folder.value = (await getOptions()).global.savesSyncFolder ?? ''))

async function save(value: string) {
  folder.value = value.trim()
  await setOption(undefined, 'savesSyncFolder', folder.value || null)
}
</script>

<template>
  <OptionRow
    :label="t('saves.options.label')"
    :description="t('saves.options.description')"
  >
    <input
      class="input input-sm w-80 font-mono"
      :placeholder="t('saves.options.placeholder')"
      data-nav
      :value="folder"
      @change="save(($event.target as HTMLInputElement).value)"
    />
  </OptionRow>
</template>
