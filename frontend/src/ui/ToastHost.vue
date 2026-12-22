<script setup lang="ts">
import { arm, drop, hold, toasts, type Toast } from '../lib/feedback'
import CloseIcon from './CloseIcon.vue'
import KindIcon from './KindIcon.vue'

function run(item: Toast) {
  drop(item.id)
  item.action?.run()
}
</script>

<template>
  <div class="toasts" role="status" aria-live="polite">
    <div v-for="t in toasts" :key="t.id" class="toast" :data-kind="t.kind" @mouseenter="hold(t)" @mouseleave="arm(t)" @focusin="hold(t)" @focusout="arm(t)">
      <KindIcon :kind="t.kind" :size="26" />
      <div class="body">
        <strong>{{ t.title }}</strong>
        <span v-if="t.text">{{ t.text }}</span>
      </div>
      <button v-if="t.action" type="button" class="action" @click="run(t)">{{ t.action.label }}</button>
      <button v-if="t.kind !== 'load'" type="button" class="icon-btn" aria-label="关闭提示" @click="drop(t.id)"><CloseIcon /></button>
    </div>
  </div>
</template>

<style scoped>
.toasts {
  /* Below the buttons at the top of a page */
  position: fixed; top: 172px; right: 24px; z-index: 60; width: 380px; max-width: calc(100% - 32px);
  display: flex; flex-direction: column; gap: 10px; pointer-events: none;
}
.toast {
  display: flex; gap: 12px; align-items: flex-start; background: #fff; border: 1px solid var(--line-2); border-radius: 8px;
  padding: 14px 12px 14px 16px; box-shadow: 0 8px 24px rgba(20, 34, 79, 0.2); pointer-events: auto; animation: in 0.2s ease-out;
}
.body { flex: 1; min-width: 0; padding-top: 2px; overflow-wrap: anywhere; }
.body strong { display: block; font-size: 15px; }
.body span { display: block; font-size: 13px; color: var(--muted); }
.action { flex: none; height: 28px; border: 0; background: transparent; padding: 0 6px; color: var(--link); font-weight: 700; }
@keyframes in { from { transform: translateX(24px); } }
@media (max-width: 480px) {
  .toasts { top: auto; bottom: 16px; left: 16px; right: 16px; width: auto; max-width: none; }
}
@media (prefers-reduced-motion: reduce) { .toast { animation: none; } }
</style>
