<script setup lang="ts">
import { computed, watch } from 'vue'
import { api, DelayedStatus } from '../lib/api'
import { dueText, useDelayedActions } from '../lib/delayed'
import { clockText, dateText, DAY, durationText, HOUR, MINUTE, now, parse, startOfDay } from '../lib/time'
import { useLoad, useQuery, useTyped } from '../lib/use'
import EmptyState from '../ui/EmptyState.vue'
import LoadState from '../ui/LoadState.vue'
import PagerBar from '../ui/PagerBar.vue'
import StatusTag from '../ui/StatusTag.vue'

const { query, set, clear } = useQuery({ status: '', topic: '', key: '', worker: '', days: '7', from: '', to: '', page: '1', size: '10' })
const topic = useTyped(() => query.topic, (value) => set({ topic: value }))
const key = useTyped(() => query.key, (value) => set({ key: value }))

function range() {
  const today = startOfDay(now.value)
  if (query.days === 'custom') return { from: query.from, to: query.to && dateText(parse(query.to)! + DAY) }
  return query.days === 'all' ? {} : { from: dateText(today - (Number(query.days) - 1) * DAY) }
}
const { data, message, reload } = useLoad(() => api.delayedTasks({
  status: query.status === '' ? '' : Number(query.status), topic: query.topic, contentKey: query.key, worker: query.worker, ...range(),
  page: Number(query.page), size: Number(query.size),
}), { every: 30_000 })
const due = useLoad(api.delayedDue, { every: 30_000 })
const options = useLoad(api.delayedOptions)
const actions = useDelayedActions(() => Promise.all([reload(true), due.reload(true)]))
watch(query, () => reload())

const TABS = [['', '全部'], ['1', '已创建'], ['2', '已就绪'], ['3', '已完成'], ['4', '异常'], ['0', '已作废']] as const
const count = (status: string) => {
  const counts = data.value?.counts
  if (!counts) return ''
  return status === '' ? Object.values(counts).reduce((a, b) => a + b, 0) : (counts[status] ?? 0)
}
const filtered = computed(() => !!(query.status || query.topic || query.key || query.worker) || query.days !== '7')
const lead = computed(() => {
  if (!due.data.value) return ''
  const soon = due.data.value.rows.length
  const failed = data.value?.counts[DelayedStatus.failed] ?? 0
  return `一小时内${soon ? `有 ${soon}${due.data.value.more ? ' 个以上' : ' 个'}任务要执行` : '没有任务要执行'}${failed ? `，${failed} 个回调失败` : ''}`
})

/** Rows of the next hour by topic. Labels too close to the one before are left out; the mark stays. */
const start = computed(() => Math.floor(now.value / MINUTE) * MINUTE)
const topics = computed(() => {
  const rows = new Map<string, { id: string; at: number; label: string; time: number; title: string }[]>()
  for (const r of due.data.value?.rows ?? []) {
    const time = parse(r.time)!
    const at = ((time - start.value) / HOUR) * 100
    if (at < 0 || at > 100) continue
    if (!rows.has(r.topic)) rows.set(r.topic, [])
    rows.get(r.topic)!.push({ id: r.id, at, time, label: '', title: `${r.contentKey}，${clockText(time, true)}` })
    rows.get(r.topic)!.at(-1)!.label = `尾号 ${r.contentKey.slice(-4)}`
  }
  for (const marks of rows.values()) {
    let end = -100
    for (const m of marks) {
      if (m.at - end < 0 || m.at > 91) m.label = ''
      else end = m.at + 9
    }
  }
  return [...rows].slice(0, 6)
})
</script>

<template>
  <div class="head">
    <div><h1>延时任务</h1><p class="lead">{{ lead }}</p></div>
    <RouterLink class="btn cta" to="/delayed/new">创建延时任务</RouterLink>
  </div>

  <section v-if="topics.length" class="card" aria-labelledby="hour">
    <h2 id="hour">接下来一小时</h2>
    <div class="scroll">
      <div class="hour">
        <div class="line ruler"><span /><div><span v-for="i in 6" :key="i" :class="{ now: i === 1 }" :style="{ left: `${((i - 1) / 6) * 100}%` }">{{ i === 1 ? '现在 ' : '' }}{{ clockText(start + (i - 1) * 10 * MINUTE) }}</span></div></div>
        <div v-for="[name, marks] in topics" :key="name" class="line">
          <strong :title="name">{{ name }}</strong>
          <div class="marks"><RouterLink v-for="m in marks" :key="m.id" :to="`/delayed/${m.id}`" :title="m.title" :aria-label="m.title" :style="{ left: `${m.at.toFixed(2)}%` }">{{ m.label }}</RouterLink></div>
        </div>
      </div>
    </div>
  </section>

  <section class="card" aria-label="延时任务列表">
    <div class="filters">
      <div class="tabs" role="group" aria-label="按状态筛选">
        <button v-for="[value, text] in TABS" :key="value" type="button" class="tab" :aria-pressed="query.status === value" @click="set({ status: value })">{{ text }} <span>{{ count(value) }}</span></button>
      </div>
      <label>主题<input v-model="topic" class="input" type="search" style="width: 110px" /></label>
      <label>业务关键字<input v-model="key" class="input" type="search" style="width: 130px" /></label>
      <label>节点<select class="input" style="width: 120px" :value="query.worker" @change="set({ worker: ($event.target as HTMLSelectElement).value })"><option value="">全部节点</option><option v-for="w in options.data.value?.workers" :key="w.name">{{ w.name }}</option></select></label>
      <label>创建日期<select class="input" style="width: 120px" :value="query.days" @change="set({ days: ($event.target as HTMLSelectElement).value })"><option value="1">今天</option><option value="7">最近 7 天</option><option value="30">最近 30 天</option><option value="all">全部日期</option><option value="custom">自定义</option></select></label>
      <template v-if="query.days === 'custom'">
        <label>从<input class="input" type="date" :value="query.from" @change="set({ from: ($event.target as HTMLInputElement).value })" /></label>
        <label>到<input class="input" type="date" :value="query.to" @change="set({ to: ($event.target as HTMLInputElement).value })" /></label>
      </template>
    </div>

    <LoadState v-if="message || !data || !options.data.value" :message="message || options.message.value" title="列表加载失败" @retry="reload(); options.reload()" />
    <EmptyState v-else-if="!data.rows.length && filtered" title="没有符合条件的延时任务" text="换个关键字，或者清空筛选条件再试。"><button type="button" class="btn" @click="clear">清空筛选条件</button></EmptyState>
    <EmptyState v-else-if="!data.rows.length" title="最近 7 天没有延时任务" text="业务系统可以通过接口创建，也可以在这里手动创建。">
      <div class="row center"><button type="button" class="btn" @click="set({ days: 'all' })">查看全部日期</button><RouterLink class="btn cta" to="/delayed/new">创建延时任务</RouterLink></div>
    </EmptyState>
    <template v-else>
      <div class="scroll">
        <table class="table" style="min-width: 1080px">
          <thead><tr>
            <th scope="col" style="width: 20%">主题与业务关键字</th><th scope="col" style="width: 9%">来源</th><th scope="col" style="width: 18%">执行时间</th><th scope="col" style="width: 8%">延迟</th>
            <th scope="col" style="width: 10%">执行节点</th><th scope="col" class="right" style="width: 8%">重试次数</th><th scope="col" style="width: 9%">状态</th><th scope="col" class="right" style="width: 18%">操作</th>
          </tr></thead>
          <tbody>
            <tr v-for="t in data.rows" :key="t.id">
              <th scope="row"><RouterLink class="name" :to="`/delayed/${t.id}`">{{ t.topic }}</RouterLink><span class="small">{{ t.contentKey }}</span></th>
              <td>{{ t.sourceApp }}</td>
              <td><span class="num">{{ dueText(t, options.data.value.settings.absolute)[0] }}</span><span class="small block">{{ dueText(t, options.data.value.settings.absolute)[1] }}</span></td>
              <td>{{ durationText(t.delayTimeSpan) }}</td>
              <td>{{ t.workers.join('、') }}</td>
              <td class="right"><span class="num">{{ t.retries }}</span></td>
              <td><StatusTag of="delayed" :value="t.status" /></td>
              <td>
                <div class="actions">
                  <RouterLink class="link" :to="`/delayed/${t.id}`">日志</RouterLink>
                  <button v-if="t.status === DelayedStatus.ready || t.status === DelayedStatus.created || t.status === DelayedStatus.failed" type="button" class="link" @click="actions.execute(t)">立即执行</button>
                  <button v-if="t.status !== DelayedStatus.ready" type="button" class="link" @click="actions.reset(t)">重置</button>
                  <button v-if="t.status === DelayedStatus.ready || t.status === DelayedStatus.created" type="button" class="link danger" @click="actions.void(t)">作废</button>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <PagerBar :total="data.total" :page="Number(query.page)" :size="Number(query.size)" @change="(page, size) => set({ page: String(page), size: String(size) })" />
    </template>
  </section>
</template>

<style scoped>
.hour { min-width: 720px; margin-top: 12px; }
.line { display: grid; grid-template-columns: 140px minmax(0, 1fr); align-items: center; border-top: 1px solid var(--line); }
.line strong { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; padding-right: 12px; }
.ruler { border: 0; }
.ruler div { position: relative; height: 22px; font-family: var(--num); font-size: 13px; font-weight: 600; color: var(--muted); }
.ruler div span { position: absolute; white-space: nowrap; }
.ruler .now { background: var(--yellow); color: var(--navy); padding: 0 8px; }
.marks { position: relative; height: 40px; }
.marks a { position: absolute; top: 6px; height: 28px; border-left: 3px solid var(--navy); padding-left: 7px; line-height: 28px; font: 600 13px/28px var(--num); white-space: nowrap; color: var(--navy); text-decoration: none; }
.marks a:hover { background: #fff4cc; z-index: 1; }
.center { justify-content: center; }
</style>
