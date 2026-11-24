<script setup lang="ts">
import { useRouter } from 'vue-router'
import { Tv } from 'lucide-vue-next'
import { t } from './i18n'

const router = useRouter()
</script>

<template>
  <button type="button" class="btn btn-secondary btn-sm gap-2" @click="router.push('/bigpicture')">
    <Tv class="size-4" aria-hidden="true" /> {{ t('bigpicture.button') }}
  </button>
</template>
