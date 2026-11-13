<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { OptionRow } from '@any360/ui'
import { getOptions, setOption } from '@any360/launcher'

/** Options › Interface: when the launcher switches to Big Picture by itself. Both on by default. */
const withGamepad = ref(true)
const onTv = ref(true)
onMounted(async () => {
  const { global } = await getOptions()
  withGamepad.value = global.bigPictureWithGamepad !== 'false'
  onTv.value = global.bigPictureOnTv !== 'false'
})

async function toggle(key: 'bigPictureWithGamepad' | 'bigPictureOnTv', value: boolean) {
  ;(key === 'bigPictureWithGamepad' ? withGamepad : onTv).value = value
  await setOption(undefined, key, String(value))
}
</script>

<template>
  <OptionRow label="Big Picture avec une manette" description="Passer en Big Picture dès qu’une manette se connecte.">
    <input type="checkbox" class="toggle toggle-primary" data-nav :checked="withGamepad" @change="toggle('bigPictureWithGamepad', ($event.target as HTMLInputElement).checked)" />
  </OptionRow>
  <OptionRow label="Big Picture sur Steam Deck et téléviseur" description="Démarrer en Big Picture sur un Steam Deck ou depuis le mode Big Picture de Steam.">
    <input type="checkbox" class="toggle toggle-primary" data-nav :checked="onTv" @change="toggle('bigPictureOnTv', ($event.target as HTMLInputElement).checked)" />
  </OptionRow>
</template>
