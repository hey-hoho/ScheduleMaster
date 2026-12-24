<script setup lang="ts">
import type { Kind } from '../lib/feedback'
import CloseIcon from './CloseIcon.vue'
import KindIcon from './KindIcon.vue'

withDefaults(defineProps<{ kind?: Kind; title: string; text?: string; closable?: boolean }>(), { kind: 'info' })
defineEmits<{ close: [] }>()
</script>

<template>
  <div class="alert" :class="kind" :role="kind === 'err' ? 'alert' : 'note'">
    <KindIcon :kind="kind" />
    <div class="body">
      <div class="text"><strong>{{ title }}</strong><span v-if="text">{{ text }}</span></div>
      <slot />
    </div>
    <button v-if="closable" type="button" class="icon-btn" aria-label="关闭提示" @click="$emit('close')"><CloseIcon /></button>
  </div>
</template>

<style scoped>
.alert { display: flex; gap: 12px; align-items: flex-start; border-radius: 8px; padding: 14px 16px; background: #e3eafb; }
.warn { background: var(--pale); }
.err { background: #fbe3df; }
.ok { background: #ddf0f4; }
.body { flex: 1 1 auto; min-width: 0; display: flex; flex-wrap: wrap; gap: 8px 20px; align-items: center; justify-content: space-between; }
.text { min-width: 0; flex: 1 1 240px; overflow-wrap: anywhere; }
.text strong { font-size: 15px; }
.text span { display: block; }
</style>
