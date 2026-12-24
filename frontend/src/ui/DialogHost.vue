<script setup lang="ts">
import { nextTick, ref, watch } from 'vue'
import { accept, dialog } from '../lib/feedback'
import CloseIcon from './CloseIcon.vue'
import KindIcon from './KindIcon.vue'

const box = ref<HTMLElement>()
let back: Element | null = null

watch(dialog, async (state, was) => {
  if (state && !was) back = document.activeElement
  await nextTick()
  if (state) {
    // What cannot be undone must not happen by pressing Enter
    const safe = state.kind === 'warn' && state.cancel !== false
    box.value?.querySelector<HTMLElement>(safe ? '[data-no]' : '[data-ok]')?.focus()
  } else if (back instanceof HTMLElement && back.isConnected) {
    back.focus()
  }
})

function shut() {
  if (dialog.value && !dialog.value.busy) dialog.value.close(false)
}

function keydown(e: KeyboardEvent) {
  if (e.key === 'Escape') { e.stopPropagation(); shut() }
  if (e.key !== 'Tab' || !box.value) return
  const stops = [...box.value.querySelectorAll<HTMLElement>('button, a[href], [tabindex="0"]')]
  const at = stops.indexOf(document.activeElement as HTMLElement)
  if (e.shiftKey ? at <= 0 : at === stops.length - 1) {
    e.preventDefault()
    stops[e.shiftKey ? stops.length - 1 : 0]?.focus()
  }
}
</script>

<template>
  <div v-if="dialog" class="veil" @mousedown.self="shut" @keydown="keydown">
    <div id="dialog" ref="box" class="box pop" :class="{ long: dialog.body }" :role="dialog.kind === 'warn' || dialog.kind === 'err' ? 'alertdialog' : 'dialog'" aria-modal="true" aria-labelledby="dialog-title" tabindex="-1" :style="{ maxWidth: dialog.width ?? '460px' }">
      <div class="top">
        <KindIcon v-if="dialog.kind" :kind="dialog.kind" :size="26" />
        <h2 id="dialog-title">{{ dialog.title }}</h2>
        <button type="button" class="icon-btn" aria-label="关闭" @click="shut"><CloseIcon /></button>
      </div>
      <p v-if="dialog.text">{{ dialog.text }}</p>
      <ul v-if="dialog.list"><li v-for="line in dialog.list" :key="line">{{ line }}</li></ul>
      <pre v-if="dialog.pre" tabindex="0">{{ dialog.pre }}</pre>
      <div v-if="dialog.body" class="body" tabindex="0" role="region" aria-labelledby="dialog-title"><component :is="dialog.body" /></div>
      <p v-if="dialog.error" class="error" role="alert">{{ dialog.error }}</p>
      <div class="buttons">
        <button v-if="dialog.cancel !== false" type="button" class="btn" data-no @click="shut">{{ dialog.cancel ?? '取消' }}</button>
        <button type="button" class="btn" :class="dialog.kind === 'warn' && dialog.red !== false ? 'danger' : 'primary'" data-ok :aria-disabled="dialog.busy" @click="accept(dialog)">
          <KindIcon v-if="dialog.busy" kind="load" :size="16" />{{ dialog.busy ? (dialog.doing ?? '正在处理…') : dialog.ok }}
        </button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.veil {
  position: fixed; inset: 0; z-index: 50; background: rgba(20, 34, 79, 0.55); display: flex; justify-content: center;
  align-items: flex-start; overflow-y: auto; padding: min(14vh, 150px) 16px 24px;
}
.box { width: 100%; background: #fff; border-radius: 10px; padding: 20px; box-shadow: 0 20px 60px rgba(20, 34, 79, 0.35); }
.box:focus { outline: none; }
.top { display: flex; gap: 14px; align-items: flex-start; }
h2 { flex: 1; min-width: 0; font-size: 17px; line-height: 1.5; overflow-wrap: anywhere; }
p { margin-top: 8px; line-height: 1.6; overflow-wrap: anywhere; }
ul { margin: 12px 0 0; padding: 12px 16px 12px 34px; background: var(--page); border-radius: 8px; line-height: 1.8; overflow-wrap: anywhere; }
pre { margin-top: 14px; max-height: 50vh; overflow: auto; white-space: pre-wrap; overflow-wrap: anywhere; }
.long { display: flex; flex-direction: column; max-height: calc(100vh - min(14vh, 150px) - 24px); }
.body { flex: 1 1 auto; min-height: 0; margin-top: 16px; overflow-y: auto; overscroll-behavior: contain; }
.buttons { display: flex; flex-wrap: wrap; justify-content: flex-end; gap: 12px; margin-top: 20px; }
</style>
