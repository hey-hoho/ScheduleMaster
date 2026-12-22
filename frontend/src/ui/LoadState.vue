<script setup lang="ts">
import InlineAlert from './InlineAlert.vue'

/** Stands in for a page or a table until its data is there */
withDefaults(defineProps<{ message?: string; title?: string; rows?: number }>(), { rows: 5, title: '加载失败' })
defineEmits<{ retry: [] }>()
const WIDTHS = ['70%', '55%', '80%', '62%', '74%']
</script>

<template>
  <InlineAlert v-if="message" kind="err" :title="title" :text="message">
    <button type="button" class="btn" @click="$emit('retry')">重新加载</button>
  </InlineAlert>
  <div v-else class="outline" role="img" aria-label="正在加载">
    <div v-for="n in rows" :key="n"><span :style="{ width: WIDTHS[n % 5] }" /><span style="width: 80%" /><span style="width: 60%" /></div>
  </div>
</template>

<style scoped>
/* Fast answers should not make the page flash */
.outline { display: flex; flex-direction: column; gap: 18px; padding: 12px 0; animation: show 0.2s 0.15s both; }
.outline div { display: grid; grid-template-columns: 2fr 1fr 1fr; gap: 24px; align-items: center; }
.outline span { display: block; height: 14px; border-radius: 4px; background: var(--line); }
@keyframes show { from { opacity: 0; } }
</style>
