<script setup lang="ts">
import { computed, ref } from 'vue'
import { ChevronLeft, ChevronRight } from 'lucide-vue-next'
import { adjust } from '../composables/useSpatialNav'

/**
 * A setting chosen among a few values. On the desktop: a drop-down list. In
 * Big Picture (tv): no list to open, the value between two arrows, as in a
 * game's menu — left / right go through the values, the marks under it say
 * how many there are and which one is set. The select stays behind the arrows
 * (out of sight): the controller navigation and screen readers use it.
 */
const props = defineProps<{ options: { value: string; label: string }[]; label?: string; option?: string; disabled?: boolean; tv?: boolean }>()
const model = defineModel<string>({ required: true })
defineOptions({ inheritAttrs: false })

const select = ref<HTMLSelectElement | null>(null)
const at = computed(() => props.options.findIndex(o => o.value === model.value))
const step = (delta: 1 | -1) => select.value && adjust(select.value, delta)
</script>

<template>
  <div v-if="tv" class="relative flex h-12 w-[26rem] items-center rounded-field bg-base-300" :class="{ 'opacity-40': disabled }" data-choice>
    <select ref="select" v-model="model" v-bind="$attrs" class="sr-only" data-nav tabindex="-1" :data-option="option" :aria-label="label" :disabled="disabled">
      <option v-for="o in options" :key="o.value" :value="o.value">{{ o.label }}</option>
    </select>
    <button type="button" tabindex="-1" aria-hidden="true" class="grid h-full w-14 place-items-center" :class="{ 'opacity-20': at <= 0 }" :disabled="disabled" @click="step(-1)">
      <ChevronLeft class="size-8" />
    </button>
    <div class="flex min-w-0 flex-1 flex-col items-center gap-1" aria-hidden="true">
      <span class="max-w-full truncate text-lg font-semibold" data-choice-value>{{ options[at]?.label ?? '—' }}</span>
      <span class="flex gap-1">
        <i v-for="(o, index) in options" :key="o.value" class="h-1 w-3 rounded-full" :class="index === at ? 'bg-accent' : 'bg-base-content/20'" />
      </span>
    </div>
    <button type="button" tabindex="-1" aria-hidden="true" class="grid h-full w-14 place-items-center" :class="{ 'opacity-20': at >= options.length - 1 }" :disabled="disabled" @click="step(1)">
      <ChevronRight class="size-8" />
    </button>
  </div>
  <select v-else v-model="model" v-bind="$attrs" class="select select-sm w-48" :data-option="option" :aria-label="label" :disabled="disabled">
    <option v-for="o in options" :key="o.value" :value="o.value">{{ o.label }}</option>
  </select>
</template>
