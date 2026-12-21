<script setup lang="ts">
import { nextTick, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { ArrowLeft } from 'lucide-vue-next'
import { ButtonHints, useGamepad, useSpatialNav, useTvScreen } from '@any360/ui'
import StoreView from './StoreView.vue'
import { t } from './i18n'

/**
 * The store for Big Picture (a TV screen): the same catalog, full screen and
 * scaled to the screen, moved through with the controller; B (Échap) goes
 * back to Big Picture, closing a window first. Play goes back to Big Picture
 * with that game selected.
 */
const router = useRouter()
const root = ref<HTMLElement | null>(null)
const close = () => router.push('/bigpicture')

useTvScreen()
const firstAction = () => root.value?.querySelector<HTMLElement>('article [data-nav]:not([disabled])')
const { move, back } = useSpatialNav(root, { onBack: close, start: firstAction })
useGamepad({ move, back })

/** The first title's action takes the focus once the catalog is there. */
async function focusFirst() {
  for (let i = 0; i < 40 && !firstAction(); i++) {
    await new Promise(r => setTimeout(r, 100))
  }
  if (!root.value?.contains(document.activeElement)) {
    firstAction()?.focus()
  }
}

onMounted(async () => {
  await nextTick()
  void focusFirst()
})
</script>

<template>
  <div ref="root" class="flex h-screen flex-col bg-base-100" data-store-tv>
    <header class="flex items-center gap-4 px-10 pt-4">
      <button type="button" data-nav class="btn btn-ghost gap-2" @click="close">
        <ArrowLeft class="size-5" aria-hidden="true" /> {{ t('store.tv.back') }}
      </button>
    </header>
    <StoreView tv class="min-h-0 flex-1 px-4" />
    <ButtonHints :hints="[
      { button: 'A', label: t('store.tv.select') },
      { button: 'B', label: t('store.tv.back') },
    ]" />
  </div>
</template>
