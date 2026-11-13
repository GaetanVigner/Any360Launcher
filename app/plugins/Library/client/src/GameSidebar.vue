<script setup lang="ts">
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { LibrarySidebar, type Game } from '@any360/ui'
import { games } from '@any360/launcher'

/** The game list beside a game page. */
defineProps<{ selectedId?: string }>()
const router = useRouter()
const query = ref('')
const select = (game: Game) => router.push({ name: 'game', params: { id: game.id } })
</script>

<template>
  <LibrarySidebar v-model:query="query" :games="games" :selected-id="selectedId" @select="select" />
</template>
