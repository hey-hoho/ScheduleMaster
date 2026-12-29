<script setup lang="ts">
import { computed, onBeforeUnmount, ref, shallowRef, watch } from 'vue'
import { useRoute } from 'vue-router'
import crab from '../assets/icon.png'
import { api, LogCategory, RunResult, TaskStatus, TaskType, TriggerType, type Log, type Trace } from '../lib/api'
import { ask, copy, messageOf } from '../lib/feedback'
import { reasonOf, splitLog } from '../lib/format'
import { useTaskActions } from '../lib/tasks'
import { clockText, dateText, DAY, momentText, now, parse, startOfDay } from '../lib/time'
import { useLoad, useQuery } from '../lib/use'
import BackLink from '../ui/BackLink.vue'
import EmptyState from '../ui/EmptyState.vue'
import EventLine, { type Event } from '../ui/EventLine.vue'
import LoadState from '../ui/LoadState.vue'
import PagerBar from '../ui/PagerBar.vue'
import StatusTag from '../ui/StatusTag.vue'
import TrailBar from '../ui/TrailBar.vue'
import NotFoundPage from './NotFoundPage.vue'

const id = useRoute().params.id as string
const { query, set, clear } = useQuery({ days: '7', result: '', run: '', page: '1', size: '10' })
const CHART = 30

const task = useLoad(() => api.task(id), { every: 30_000 })
const chart = useLoad(() => api.traces(id, { page: 1, size: CHART }), { every: 30_000 })
const from = () => (query.days === 'all' ? undefined : dateText(startOfDay(now.value) - (Number(query.days) - 1) * DAY))
const runs = useLoad(
  () => api.traces(id, { result: query.result === '' ? '' : Number(query.result), from: from(), page: Number(query.page), size: Number(query.size) }), { every: 30_000 })
watch(() => [query.days, query.result, query.page, query.size], () => runs.reload())
const actions = useTaskActions(() => Promise.all([task.reload(true), chart.reload(true), runs.reload(true)]))

const view = computed(() => task.data.value?.view)
/** The run on the right: the chosen one, or else the newest */
const picked = shallowRef<Trace>()
watch([() => query.run, runs.data, chart.data], () => {
  const known = [...(runs.data.value?.rows ?? []), ...(chart.data.value?.rows ?? [])]
  const newest = runs.data.value?.rows[0]
  // The address may name a run that is on another page or gone by now
  picked.value = query.run ? (known.find((x) => x.id === query.run) ?? picked.value ?? newest) : newest
})

const logs = shallowRef<Log[]>()
const logsError = ref('')
async function loadLogs() {
  const run = picked.value
  if (!run) return
  try {
    const found = await api.traceLogs(id, run.id)
    if (picked.value?.id === run.id) { logs.value = found; logsError.value = '' }
  } catch (e) {
    if (picked.value?.id === run.id) { logs.value = undefined; logsError.value = messageOf(e) }
  }
}
watch(() => picked.value && `${picked.value.id} ${picked.value.result}`, (key, was) => {
  if (key?.split(' ')[0] !== was?.split(' ')[0]) logs.value = undefined
  void loadLogs()
})
// The workers write logs every few seconds, so the last lines of a run arrive after its result. Follow a run that is new.
const fresh = computed(() => {
  const run = picked.value
  return !!run && now.value - parse(run.end ?? run.start)! < (run.end ? 12_000 : 60_000)
})
const follow = setInterval(() => {
  if (document.hidden || !fresh.value) return
  if (picked.value!.end) void loadLogs()
  else for (const x of [runs, chart]) if (!x.loading.value) void x.reload(true)
}, 2000)
onBeforeUnmount(() => clearInterval(follow))

const RESULTS: Record<number, string> = {
  [RunResult.success]: '这次跑成功了', [RunResult.failed]: '这次没有跑成功', [RunResult.conflict]: '这次没有运行', [RunResult.none]: '这次还没有结果', [RunResult.missed]: '错过了运行',
}
const failure = computed(() => logs.value?.find((x) => x.category === LogCategory.error))
const isTimeout = computed(() => view.value?.metaType === TaskType.http && /HttpClient\.Timeout/.test(`${failure.value?.message} ${failure.value?.stackTrace}`))

/** The log says how many runs were missed and why */
const missedText = computed(() => logs.value?.[0]?.message ?? '到了计划的时间，但是没能及时开始运行，已经跳过。')
const summary = computed(() => {
  const run = picked.value
  if (!run) return ''
  if (run.result === RunResult.success) return `在 ${run.node} 上运行，用时 ${seconds(run.seconds)} 秒。`
  if (run.result === RunResult.conflict) return '上一次还没运行完，或者已经由其他节点运行，这一次就取消了。'
  if (run.result === RunResult.none) return `正在 ${run.node} 上运行，或者节点中途退出了。`
  if (run.result === RunResult.missed) return missedText.value
  if (isTimeout.value) return '对方接口在规定时间内没有响应，系统停止了等待。'
  return failure.value ? reasonOf(failure.value.message).split('\n')[0]!.slice(0, 200) : fresh.value ? '日志还在写入，几秒后会显示原因。' : '没有找到这次运行的日志，可能已经被清理。'
})

const TRIGGERS: Record<number, string> = { [TriggerType.plan]: '定时', [TriggerType.manual]: '手动', [TriggerType.task]: '前置任务' }
const kindOf = (run: Trace) => TRIGGERS[run.triggerType] ?? '没有记录'

const events = computed<Event[]>(() => {
  const run = picked.value
  if (!run) return []
  // It did not start, and the text above already says everything
  if (run.result === RunResult.missed) return []
  const time = (text: string) => clockText(parse(text)!, true)
  const list = (logs.value ?? []).map<Event>((log) => {
    const [title, why] = splitLog(log.message)
    return { time: time(log.time), title, text: why || undefined, bad: log.category === LogCategory.error, good: false }
  })
  const request = list.findIndex((x) => x.title.startsWith('即将请求：'))
  const start: Event = { time: time(run.start), title: `${run.node} 开始运行`, text: request >= 0 ? list.splice(request, 1)[0]!.title : undefined }
  if (!list.length && run.end && run.result === RunResult.success) list.push({ time: time(run.end), title: '运行成功' })
  if (run.result === RunResult.success && run.end && list.length) list.at(-1)!.good = !list.at(-1)!.bad
  return [start, ...list]
})

const seconds = (x: number) => (x < 10 ? x.toFixed(x < 0.1 && x > 0 ? 3 : 1) : Math.round(x).toLocaleString('en-US'))
const bars = computed(() => [...(chart.data.value?.rows ?? [])].reverse())
const longest = computed(() => Math.max(0.001, ...bars.value.map((x) => x.seconds)))
/** Label the runs that stand out, so that the numbers do not run into each other */
const labelled = (x: Trace) => x.result === RunResult.failed || x.seconds >= longest.value * 0.6
const kindOfBar = (x: Trace) => (x.result === RunResult.success ? 'good' : x.result === RunResult.failed ? 'bad' : x.result === RunResult.missed ? 'missed' : 'off')
const BARS = { good: '成功', bad: '失败', missed: '错过', off: '没有结果' }
/** Only what is in the chart */
const legend = computed(() => Object.entries(BARS).filter(([kind]) => bars.value.some((x) => kindOfBar(x) === kind)))
const tellBar = (x: Trace) => `${momentText(parse(x.start)!)}，${BARS[kindOfBar(x)]}${x.result === RunResult.missed ? '' : `，${seconds(x.seconds)} 秒`}`
const span = computed(() => {
  const [first, last] = [bars.value[0], bars.value.at(-1)]
  return first && last ? `最近 ${bars.value.length} 次，${momentText(parse(first.start)!)} 至 ${momentText(parse(last.start)!)}` : ''
})
const every = computed(() => Math.max(1, Math.ceil(bars.value.length / 7)))

async function enlarge(log: Log) {
  const text = `${reasonOf(log.message)}\n${log.stackTrace ?? ''}`.trim()
  if (await ask({ title: '堆栈信息', width: '820px', pre: text, cancel: '关闭', ok: '复制内容' })) await copy(text, '已复制堆栈信息')
}
</script>

<template>
  <NotFoundPage v-if="task.missing.value" />
  <template v-else>
    <TrailBar :up="[['任务列表', '/tasks'], [view?.title ?? '任务详情', `/tasks/${id}`]]" at="运行日志" />
    <div class="head">
      <h1>{{ view ? `${view.title}的运行日志` : '运行日志' }}</h1>
      <div class="row">
        <BackLink :to="`/tasks/${id}`" />
        <template v-if="view">
          <button v-if="view.status === TaskStatus.running" type="button" class="btn" @click="actions.pause(view)">暂停任务</button>
          <button v-if="view.status === TaskStatus.running" type="button" class="btn primary" @click="actions.run(view)">立即运行</button>
          <button v-if="view.status === TaskStatus.paused" type="button" class="btn primary" @click="actions.resume(view)">恢复任务</button>
          <button v-if="view.status === TaskStatus.stopped" type="button" class="btn primary" @click="actions.start(view)">启动任务</button>
        </template>
      </div>
    </div>

    <section v-if="bars.length > 1" class="card">
      <div class="between"><h2>每次运行耗时</h2><div class="legend small"><span>{{ span }}</span><span v-for="[kind, text] in legend" :key="kind"><i :class="kind" />{{ text }}</span></div></div>
      <div class="scroll">
        <div class="chart" :style="{ gridTemplateColumns: `repeat(${bars.length}, minmax(14px, ${bars.length < 12 ? '60px' : '1fr'}))` }" role="group" aria-label="每次运行耗时柱状图">
          <button v-for="(b, i) in bars" :key="b.id" type="button" :aria-pressed="picked?.id === b.id" :aria-label="tellBar(b)" :title="tellBar(b)" @click="set({ run: b.id, page: query.page })">
            <span :class="{ bad: b.result === RunResult.failed }">{{ labelled(b) ? seconds(b.seconds) : '' }}</span>
            <i :class="{ bad: b.result === RunResult.failed, off: kindOfBar(b) === 'off', missed: kindOfBar(b) === 'missed' }" :style="{ height: `${Math.max(3, (b.seconds / longest) * 98)}px` }" />
            <small>{{ i % every === 0 ? clockText(parse(b.start)!) : '' }}</small>
          </button>
        </div>
      </div>
    </section>

    <div class="split">
      <section class="card runs">
        <div class="between top">
          <h2>运行记录</h2>
          <div class="pills">
            <select class="input" aria-label="日期范围" :value="query.days" @change="set({ days: ($event.target as HTMLSelectElement).value, run: '' })">
              <option value="1">今天</option><option value="7">最近 7 天</option><option value="30">最近 30 天</option><option value="all">全部日期</option>
            </select>
            <select class="input" aria-label="运行结果" :value="query.result" @change="set({ result: ($event.target as HTMLSelectElement).value, run: '' })">
              <option value="">全部结果</option><option value="1">运行成功</option><option value="2">运行失败</option><option value="3">互斥取消</option><option value="4">错过</option><option value="0">无结果</option>
            </select>
          </div>
        </div>
        <LoadState v-if="runs.message.value || !runs.data.value" :message="runs.message.value" title="运行记录加载失败" @retry="runs.reload()" />
        <EmptyState v-else-if="!runs.data.value.rows.length" title="没有运行记录" :text="query.result || query.days !== 'all' ? '这段时间没有符合条件的运行，换个条件再试。' : '任务运行以后，这里会显示每次的结果。'">
          <button v-if="query.result || query.days !== '7'" type="button" class="btn" @click="clear">清空筛选条件</button>
        </EmptyState>
        <template v-else>
          <div class="scroll">
            <table class="table" style="min-width: 540px">
              <thead><tr><th scope="col" style="width: 20%">开始时间</th><th scope="col" style="width: 16%">节点</th><th scope="col" style="width: 25%">触发</th><th scope="col" class="right" style="width: 18%">耗时（秒）</th><th scope="col" style="width: 21%">结果</th></tr></thead>
              <tbody>
                <tr v-for="r in runs.data.value.rows" :key="r.id" :class="{ picked: picked?.id === r.id }" @click="set({ run: r.id, page: query.page })">
                  <th scope="row"><button type="button" class="num" :aria-current="picked?.id === r.id ? 'true' : undefined">{{ momentText(parse(r.start)!) }}</button></th>
                  <td>{{ r.node }}</td>
                  <td>{{ kindOf(r) }}<span v-if="r.triggerName" class="small block anywhere">{{ r.triggerName }}</span></td>
                  <td class="right"><span class="num">{{ r.end && r.result !== RunResult.missed ? seconds(r.seconds) : '-' }}</span></td>
                  <td><StatusTag of="run" :value="r.result" /></td>
                </tr>
              </tbody>
            </table>
          </div>
          <PagerBar :total="runs.data.value.total" :more="runs.data.value.more" :page="Number(query.page)" :size="Number(query.size)" @change="(page, size) => set({ page: String(page), size: String(size), run: '' })" />
        </template>
      </section>

      <section v-if="picked" class="card detail" aria-live="polite" aria-label="运行详情">
        <div class="title">
          <img :src="crab" alt="" class="crab" :class="{ offline: picked.result === RunResult.failed, busy: picked.result === RunResult.none }" width="56" height="56" />
          <div><h2>{{ momentText(parse(picked.start)!).replace(/^(\d\d:\d\d):\d\d$/, '$1') }} {{ RESULTS[picked.result] }}</h2><p class="anywhere">{{ summary }}</p>
            <p v-if="picked.triggerType === TriggerType.plan && picked.result !== RunResult.missed" class="muted">按任务的运行规则触发。</p>
            <p v-else-if="picked.triggerType === TriggerType.manual" class="muted anywhere">{{ picked.triggerName ? `由 ${picked.triggerName} 手动运行。` : '手动运行。' }}</p>
            <p v-else-if="picked.triggerType === TriggerType.task" class="muted anywhere">由前置任务 <RouterLink v-if="picked.triggerId" :to="`/tasks/${picked.triggerId}/logs`">{{ picked.triggerName }}</RouterLink><template v-else>{{ picked.triggerName }}（已删除）</template> 触发。</p>
          </div>
        </div>
        <LoadState v-if="logsError || !logs" :message="logsError" title="日志加载失败" :rows="3" @retry="loadLogs" />
        <template v-else>
          <EventLine :events="events" />
          <template v-for="log in logs" :key="log.id">
            <details v-if="log.stackTrace" class="stack-box" :open="log === failure">
              <summary>堆栈信息</summary>
              <pre tabindex="0">{{ reasonOf(log.message) }}
{{ log.stackTrace }}</pre>
              <button type="button" class="btn" @click="enlarge(log)">放大查看</button>
            </details>
          </template>
          <p v-if="isTimeout" class="note tail">超时时间可在<RouterLink to="/settings#http">系统设置</RouterLink>里修改。</p>
        </template>
      </section>
    </div>
  </template>
</template>

<style scoped>
.chart { display: grid; column-gap: 0; align-items: end; margin-top: 12px; }
.chart button { display: flex; flex-direction: column; align-items: stretch; justify-content: flex-end; height: 150px; padding: 0; border: 0; background: none; font-family: var(--num); font-weight: 600; min-width: 0; }
.chart button:hover, .chart button[aria-pressed='true'] { background: #fff4cc; }
.chart span { font-size: 13px; color: var(--muted); white-space: nowrap; align-self: center; }
.chart i { margin: 0 2px; border-radius: 3px 3px 0 0; }
i { background: var(--good); }
i.off { background: var(--line-2); }
i.bad { background: var(--bad); }
i.missed { background: var(--warn); }
.legend { display: flex; flex-wrap: wrap; gap: 4px 16px; }
.legend span { display: flex; align-items: center; gap: 6px; }
.legend i { width: 10px; height: 10px; border-radius: 2px; }
.chart span.bad { color: var(--danger); font-weight: 700; }
.chart small { flex: none; height: 26px; line-height: 20px; padding-top: 4px; border-top: 1px solid var(--field); padding-left: 1px; font-size: 13px; color: var(--muted); white-space: nowrap; text-align: left; overflow: visible; }
.runs { flex: 1.1 1 560px; }
.detail { flex: 1 1 480px; }
.top { padding-bottom: 12px; }
.top .input { width: auto; height: var(--button); }
.table .right .num { font-weight: 500; }
.table tbody tr { cursor: pointer; }
.table tbody tr.picked > * { background: #fff4cc; }
.table button { border: 0; background: none; padding: 0; }
.title { display: flex; gap: 14px; align-items: center; padding-bottom: 16px; }
.title img { flex: none; }
.title h2 { font-size: 18px; line-height: 1.35; }
.title p { margin-top: 2px; }
.stack-box { background: var(--page); border-radius: 8px; padding: 12px 18px; margin-top: 4px; }
.stack-box summary { font-weight: 700; }
.stack-box pre { padding: 8px 0 12px; white-space: pre-wrap; overflow-wrap: anywhere; max-height: 320px; overflow-y: auto; }
.tail { margin-top: 12px; }
</style>
