<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { api } from '../lib/api'
import { ask, toast } from '../lib/feedback'
import { LOG_TABS } from '../lib/format'
import { dateText, DAY, now, parse, startOfDay } from '../lib/time'
import { useErrors, useLoad } from '../lib/use'
import BackLink from '../ui/BackLink.vue'
import FormField from '../ui/FormField.vue'
import TrailBar from '../ui/TrailBar.vue'

const PRESETS = [['week', '一周前'], ['1', '一月前'], ['3', '三月前'], ['6', '半年前'], ['12', '一年前'], ['24', '两年前'], ['custom', '自定义']] as const
const { data } = useLoad(api.taskOptions)
const form = reactive({ category: '', task: '', preset: '1' as (typeof PRESETS)[number][0], from: '', to: '' })
const { errors, show, clear } = useErrors()

/** The same day some months ago, or the last day of a shorter month */
function monthsAgo(count: number) {
  const today = new Date(startOfDay(now.value))
  const first = new Date(Date.UTC(today.getUTCFullYear(), today.getUTCMonth() - count, 1))
  const days = new Date(Date.UTC(first.getUTCFullYear(), first.getUTCMonth() + 1, 0)).getUTCDate()
  return first.setUTCDate(Math.min(today.getUTCDate(), days))
}
/** Logs of this day and later stay */
const before = computed(() => {
  if (form.preset === 'custom') return form.to ? dateText(parse(form.to)! + DAY) : ''
  return dateText(form.preset === 'week' ? startOfDay(now.value) - 7 * DAY : monthsAgo(Number(form.preset)))
})
const custom = computed(() => form.preset === 'custom')
const what = computed(() => {
  const kind = LOG_TABS.find(([value]) => value === form.category)?.[1]
  const task = form.task === 'system' ? '系统' : form.task ? `“${data.value?.tasks.find((x) => x.id === form.task)?.title}”` : ''
  return `${task}${form.category ? `${kind}类型的` : task === '系统' || !task ? '' : '的'}日志`
})
const summary = computed(() => {
  if (!custom.value) return `将清理 ${before.value} 以前的${what.value}`
  if (!form.to) return '请选择要清理的日期'
  return form.from ? `将清理 ${form.from} 到 ${form.to} 的${what.value}，包含这两天` : `将清理 ${form.to} 和更早的${what.value}`
})
const done = ref('')

async function submit() {
  const found: Record<string, string> = {}
  if (custom.value && !form.to) found.to = '请选择结束日期'
  else if (custom.value && form.from && form.from > form.to) found.to = '结束日期不能早于开始日期'
  if (show(found)) return
  let count = 0
  if (!(await ask({
    kind: 'warn', title: '确定清理日志吗？', list: [summary.value, '删除后无法恢复'], ok: '清理日志', doing: '正在清理…',
    work: async () => {
      count = (await api.clearLogs({
        category: form.category ? Number(form.category) : null, systemOnly: form.task === 'system', taskId: form.task && form.task !== 'system' ? form.task : null,
        from: custom.value && form.from ? form.from : null, to: before.value,
      })).count
    },
  }))) return
  done.value = count ? `已清理 ${count.toLocaleString('en-US')} 条日志` : '没有符合条件的日志，没有删除任何内容'
  toast(count ? 'ok' : 'info', done.value)
}
</script>

<template>
  <TrailBar :up="[['系统日志', '/logs']]" at="清理日志" />
  <div class="head"><h1>清理日志</h1><BackLink to="/logs" /></div>
  <div class="split">
    <form class="card stack wide" novalidate @submit.prevent="submit">
      <div class="grid-2">
        <FormField v-slot="f" label="日志类型"><select v-bind="f" v-model="form.category" class="input"><option v-for="[value, text] in LOG_TABS" :key="value" :value="value">{{ value ? text : '全部类型' }}</option></select></FormField>
        <FormField v-slot="f" label="任务"><select v-bind="f" v-model="form.task" class="input"><option value="">全部任务</option><option value="system">系统日志</option><option v-for="t in data?.tasks" :key="t.id" :value="t.id">{{ t.title }}</option></select></FormField>
      </div>
      <FormField label="清理多久以前的日志" group>
        <div class="pills"><button v-for="[value, text] in PRESETS" :key="value" type="button" class="pill" :aria-pressed="form.preset === value" @click="form.preset = value">{{ text }}</button></div>
      </FormField>
      <div v-if="custom" class="grid-2">
        <FormField v-slot="f" label="开始日期" hint="留空表示从最早的日志开始"><input v-bind="f" v-model="form.from" class="input" type="date" @input="clear('to')" /></FormField>
        <FormField v-slot="f" label="结束日期" :error="errors.to"><input v-bind="f" v-model="form.to" class="input" type="date" @input="clear('to')" /></FormField>
      </div>
      <div class="warning"><strong aria-live="polite">{{ summary }}</strong><span>删除后无法恢复。清理完会显示删除的条数。</span><div><button type="submit" class="btn danger">清理这些日志</button></div></div>
      <p v-if="done" class="muted">{{ done }}</p>
    </form>
    <section class="card side"><h2>不想每次手动清理？</h2><p class="muted">在系统设置里填写保留天数，过期的日志和运行记录会每小时自动清理一次。</p><div><RouterLink class="btn" to="/settings">设置保留天数</RouterLink></div></section>
  </div>
</template>

<style scoped>
.split > .stack.wide, .split > .card.side { gap: 16px; }
.split > .card.side { gap: 12px; }
.warning { border: 1px solid var(--danger); border-radius: 8px; padding: 14px 16px; display: flex; flex-direction: column; gap: 6px; }
.warning strong { font-size: 16px; overflow-wrap: anywhere; }
.warning div { margin-top: 8px; }
</style>
