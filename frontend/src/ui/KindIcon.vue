<script setup lang="ts">
import type { Kind } from '../lib/feedback'

withDefaults(defineProps<{ kind: Kind | 'load'; size?: number }>(), { size: 24 })

const LOOK: Record<Kind, [string, string]> = {
  ok: ['var(--good-text)', 'M4 8.2l2.7 2.7L12 5.5'],
  err: ['var(--danger)', 'M5 5l6 6M11 5l-6 6'],
  warn: ['var(--warn)', 'M8 4v5M8 11.2v1'],
  info: ['var(--navy)', 'M8 7.2V12M8 4v1'],
}
</script>

<template>
  <svg v-if="kind === 'load'" class="spin icon" :width="size" :height="size" viewBox="0 0 16 16" aria-hidden="true">
    <circle cx="8" cy="8" r="6.5" fill="none" stroke="#D5DBE8" stroke-width="2" />
    <path d="M8 1.5a6.5 6.5 0 016.5 6.5" fill="none" stroke="#14224F" stroke-width="2" stroke-linecap="round" />
  </svg>
  <svg v-else class="icon" :width="size" :height="size" viewBox="0 0 16 16" aria-hidden="true">
    <circle cx="8" cy="8" r="8" :style="{ fill: LOOK[kind][0] }" />
    <path :d="LOOK[kind][1]" stroke="#fff" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" fill="none" />
  </svg>
</template>

<style scoped>
.icon { flex: none; display: block; }
</style>
