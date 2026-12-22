<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { RouterView, useRoute, useRouter } from 'vue-router'
import { getExtensions } from '@GaetanVigner/client'
import { AppNavbar, type Game } from '@any360/ui'
import { connectShell, refresh, sections } from './launcher'
import OptionsDialog from './components/OptionsDialog.vue'

/**
 * The core shell: title bar, the current screen, the options window, toasts.
 * Tabs and title-bar buttons come from modules (registerSection,
 * 'launcher.navbar-actions'), notices under it ('launcher.notices'); a route with meta.fullscreen (Big Picture)
 * takes the whole window.
 */
const route = useRoute()
const router = useRouter()

const optionsOpen = ref(false)
const optionsGame = ref<Game | undefined>()
const optionsCategory = ref<string | undefined>()
const toast = ref<{ message: string; kind: 'success' | 'error' | 'info' } | null>(null)
let toastTimer: number | undefined

connectShell({
  openOptions(game?: Game, category?: string) {
    optionsGame.value = game
    optionsCategory.value = category
    optionsOpen.value = true
  },
  notify(message, kind = 'info') {
    toast.value = { message, kind }
    window.clearTimeout(toastTimer)
    toastTimer = window.setTimeout(() => (toast.value = null), 4000)
  },
})

const actions = getExtensions('launcher.navbar-actions')
// Persistent notices under the title bar (LauncherUpdate); Big Picture shows them in its own header.
const notices = getExtensions('launcher.notices')
const activeSection = computed(() =>
  sections.find(s => route.path === s.to || (s.to !== '/' && route.path.startsWith(s.to)))?.id
  ?? (route.name === 'home' || route.name === 'game' ? sections.find(s => s.to === '/')?.id : undefined))

function navigate(id: string) {
  const section = sections.find(s => s.id === id)
  if (section) {
    router.push(section.to)
  }
}

// Back to the launcher (a game just closed): refresh state and playtime.
const onFocus = () => refresh()
onMounted(() => {
  refresh()
  window.addEventListener('focus', onFocus)
})
onBeforeUnmount(() => window.removeEventListener('focus', onFocus))
</script>

<template>
  <RouterView v-if="route.meta.fullscreen" />

  <div v-else class="flex h-screen flex-col">
    <AppNavbar :sections="sections" :active="activeSection" @navigate="navigate" @options="optionsGame = undefined; optionsCategory = undefined; optionsOpen = true">
      <component :is="action" v-for="(action, index) in actions" :key="index" />
    </AppNavbar>
    <component :is="notice" v-for="(notice, index) in notices" :key="`notice-${index}`" />
    <div class="min-h-0 flex-1">
      <RouterView />
    </div>
  </div>

  <OptionsDialog v-model:open="optionsOpen" :game="optionsGame" :category="optionsCategory" />

  <div v-if="toast" class="toast toast-end z-50">
    <div
      role="status"
      class="alert"
      :class="{ 'alert-success': toast.kind === 'success', 'alert-error': toast.kind === 'error', 'alert-info': toast.kind === 'info' }"
    >{{ toast.message }}</div>
  </div>
</template>
