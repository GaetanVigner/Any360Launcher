<script setup lang="ts">
import { computed } from 'vue'
import { t } from '../i18n'
import type { ReleaseState } from '../types'

/**
 * How far a port is (the Any360 catalog's "state"): alpha, beta or release.
 * Outlined, so it never reads as the install state's soft badges next to it;
 * the colour goes from warning (alpha) to success (release). Nothing for a
 * missing or unknown state, so an old catalog shows no badge.
 */
const props = withDefaults(defineProps<{ state?: ReleaseState | string | null; size?: 'xs' | 'sm' }>(), { state: null, size: 'sm' })

const kinds: Record<ReleaseState, string> = {
  alpha: 'badge-warning',
  beta: 'badge-info',
  release: 'badge-success',
}

const kind = computed(() => (props.state && props.state in kinds ? kinds[props.state as ReleaseState] : null))
</script>

<template>
  <span
    v-if="kind"
    class="badge badge-outline shrink-0 font-medium uppercase tracking-wide"
    :class="[kind, size === 'xs' ? 'badge-xs' : 'badge-sm']"
    :title="t('ui.release.hint')"
    :data-release-state="state"
  >{{ t(`ui.release.${state}`) }}</span>
</template>
