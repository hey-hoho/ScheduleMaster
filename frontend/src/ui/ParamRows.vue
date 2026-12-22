<script setup lang="ts">
import { nextTick, ref } from 'vue'
import type { Param } from '../lib/api'
import CloseIcon from './CloseIcon.vue'

/** Edit names, values and remarks, one row each */
const props = defineProps<{ label: string; add: string; remark?: boolean }>()
const rows = defineModel<Param[]>({ required: true })
const box = ref<HTMLElement>()
const MAX = 8

async function append() {
  rows.value = [...rows.value, { key: '', value: '', remark: '' }]
  await nextTick()
  box.value?.querySelector<HTMLElement>('.param:last-of-type input')?.focus()
}
</script>

<template>
  <div ref="box" class="field" role="group" :aria-label="label">
    <strong>{{ label }}</strong>
    <div v-for="(row, i) in rows" :key="i" class="param" :class="{ three: props.remark }">
      <input v-model="row.key" class="input" type="text" maxlength="50" placeholder="名称" :aria-label="`${label}第 ${i + 1} 行名称`" />
      <input v-model="row.value" class="input" type="text" maxlength="200" placeholder="值" :aria-label="`${label}第 ${i + 1} 行值`" />
      <input v-if="remark" v-model="row.remark" class="input" type="text" maxlength="200" placeholder="备注" :aria-label="`${label}第 ${i + 1} 行备注`" />
      <button type="button" class="icon-btn" :aria-label="`删除${label}第 ${i + 1} 行`" @click="rows = rows.filter((_, n) => n !== i)"><CloseIcon /></button>
    </div>
    <div><button v-if="rows.length < MAX" type="button" class="btn" @click="append">{{ add }}</button></div>
  </div>
</template>

<style scoped>
.param { display: grid; grid-template-columns: 1fr 1.4fr 32px; gap: 8px; align-items: center; }
.param.three { grid-template-columns: 1fr 1.2fr 1.2fr 32px; }
.icon-btn { margin: 0; }
@media (max-width: 600px) {
  .param.three { grid-template-columns: 1fr 1fr 32px; }
  .param.three input:nth-of-type(3) { grid-column: 1 / 3; grid-row: 2; }
}
</style>
