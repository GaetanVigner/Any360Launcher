<script setup lang="ts">
import { t } from '../i18n'
import type { KeyBinding } from '../types'
import ButtonGlyph from './ButtonGlyph.vue'

/**
 * Controls remapping, one row per Any360 action: the gamepad button and the
 * keyboard keys bound to it. Clicking a binding is where capture will start.
 */
defineProps<{ bindings: KeyBinding[] }>()
defineEmits<{ rebind: [action: string, device: 'gamepad' | 'keyboard'] }>()
</script>

<template>
  <div class="overflow-x-auto rounded-box border border-base-content/5">
    <table class="table table-zebra">
      <thead>
        <tr><th>{{ t('ui.bindings.action') }}</th><th>{{ t('ui.bindings.gamepad') }}</th><th>{{ t('ui.bindings.keyboard') }}</th></tr>
      </thead>
      <tbody>
        <tr v-for="binding in bindings" :key="binding.action">
          <td class="font-medium">{{ binding.action }}</td>
          <td>
            <button type="button" data-nav class="btn btn-ghost btn-sm" @click="$emit('rebind', binding.action, 'gamepad')">
              <ButtonGlyph :button="binding.gamepad" />
            </button>
          </td>
          <td>
            <button type="button" data-nav class="btn btn-ghost btn-sm gap-1" @click="$emit('rebind', binding.action, 'keyboard')">
              <kbd v-for="key in binding.keyboard" :key="key" class="kbd kbd-sm">{{ key }}</kbd>
            </button>
          </td>
        </tr>
      </tbody>
    </table>
  </div>
</template>
