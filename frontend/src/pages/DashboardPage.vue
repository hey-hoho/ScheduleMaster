<script setup lang="ts">
import { computed } from 'vue'
import { api, type Attention } from '../lib/api'
import { reasonOf } from '../lib/format'
import { lostText, nodeSummary } from '../lib/nodes'
import { dayPercent, ruleText, useTaskActions, vShowNow } from '../lib/tasks'
import { clockText, distanceText, HOUR, momentText, now, parse, parts, startOfDay } from '../lib/time'
import { useLoad } from '../lib/use'
import LoadState from '../ui/LoadState.vue'
import NodeCrabs from '../ui/NodeCrabs.vue'
import RunStrip from '../ui/RunStrip.vue'

const { data, message, reload } = useLoad(api.dashboard, { every: 30_000 })
const tasks = useTaskActions(() => reload(true))

const HOURS = [0, 3, 6, 9, 12, 15, 18, 21]
const n = (x: number) => x.toLocaleString('en-US')
const highest = computed(() => Math.max(1, ...(data.value?.days ?? []).map((x) => x.failed)))
const sum = (key: 'success' | 'failed') => (data.value?.days ?? []).reduce((all, x) => all + x[key], 0)
const dayOf = (text: string) => parts(parse(text)!).day

interface Card { key: string; title: string; text: string; link?: [string, string]; button?: [string, () => void] }

function card(item: Attention): Card {
  switch (item.kind) {
    case 'task-failed': {
      const next = parse(item.nextRun)
      const when = next === null ? '' : `下次运行：${momentText(next)}。`
      const error = item.error ? reasonOf(item.error).split('\n')[0]! : ''
      return {
        key: item.id,
        title: item.today ? `${item.title}今天失败了 ${item.today} 次` : `${item.title}上次没有跑成功`,
        text: [error && (error.length > 90 ? `${error.slice(0, 90)}…` : error), when].filter(Boolean).join(' '),
        link: ['看看哪里出错', `/tasks/${item.id}/logs`],
        // A task that soon runs again needs no push
        button: next === null || next - now.value > HOUR ? ['立即运行', () => void tasks.run(item)] : undefined,
      }
    }
    case 'node-offline':
      return {
        key: item.name, title: lostText({ name: item.name, lastUpdate: item.time }),
        text: '任务锁会自动回收。程序恢复后，节点会自动重新上线。', link: ['去节点管理', '/nodes'],
      }
    case 'no-worker':
      return { key: item.kind, title: '没有可以执行任务的节点', text: `${item.count} 个运行中的任务都不会执行。`, link: ['去节点管理', '/nodes'] }
    case 'task-missed':
      return {
        key: item.kind, title: item.count > 1 ? `${item.count} 个任务错过了运行` : `${item.title}错过了运行`,
        text: `最近一次是${momentText(parse(item.time)!)}${item.count > 1 ? `的${item.title}` : ''}，没能及时开始，已经跳过。`, link: ['查看原因', `/tasks/${item.id}/logs?result=4`],
      }
    case 'task-no-worker':
      return {
        key: item.kind, title: item.count > 1 ? `${item.count} 个任务没有可用的执行节点` : `${item.title}没有可用的执行节点`,
        text: '到时间也不会运行，请启用节点，或者换一个执行节点。', link: item.count > 1 ? ['去节点管理', '/nodes'] : ['查看任务', `/tasks/${item.id}`],
      }
    case 'more-failed':
      return { key: item.kind, title: `还有 ${item.count} 个任务上次没有跑成功`, text: '在任务列表里可以看到全部。', link: ['查看全部', '/tasks?tab=failed'] }
    case 'delayed-failed':
      return { key: item.kind, title: `${item.count} 个延时任务回调失败`, text: '24 小时内的回调重试后仍然没有成功。', link: ['查看延时任务', '/delayed?status=4'] }
  }
}
const cards = computed(() => (data.value?.attention ?? []).map(card))
</script>

<template>
  <h1 v-if="!data">仪表盘</h1>
  <section v-if="!data" class="card"><LoadState :message="message" title="仪表盘加载失败" @retry="reload()" /></section>
  <template v-else>
    <div class="head">
      <div>
        <h1>今天已运行 {{ n(data.today.total) }} 次，{{ data.today.failed ? `失败 ${n(data.today.failed)} 次` : '没有失败' }}</h1>
        <p class="lead">到零点前还有 {{ n(data.today.pending) }} 次待运行。累计成功 {{ n(data.total.success) }} 次，失败 {{ n(data.total.failed) }} 次。</p>
      </div>
      <RouterLink class="btn cta" to="/tasks/new">创建任务</RouterLink>
    </div>

    <section class="card" aria-labelledby="attention">
      <h2 id="attention">{{ cards.length ? `有 ${cards.length} 件事需要你处理` : '没有需要你处理的事' }}</h2>
      <p v-if="!cards.length" class="muted">{{ data.tasks ? '任务和节点都正常。' : '还没有任务，先创建一个吧。' }}</p>
      <ul v-else class="cards">
        <li v-for="(c, i) in cards" :key="c.key">
          <span><strong>{{ c.title }}</strong><span class="muted anywhere">{{ c.text }}</span></span>
          <div class="row">
            <RouterLink v-if="c.link" class="btn" :class="{ cta: i === 0 }" :to="c.link[1]">{{ c.link[0] }}</RouterLink>
            <button v-if="c.button" type="button" class="btn" @click="c.button[1]">{{ c.button[0] }}</button>
          </div>
        </li>
      </ul>
    </section>

    <section v-if="data.timeline.length" class="card stack" aria-labelledby="timeline">
      <div class="between">
        <h2 id="timeline">今日运行时刻</h2>
        <div class="legend small"><span><i class="good" />已运行</span><span><i class="bad" />失败</span><span v-if="data.timeline.some((x) => x.today.missed.length)"><i style="background: var(--warn)" />错过</span><span><i style="background: var(--line-2)" />待运行</span></div>
      </div>
      <div v-show-now class="scroll">
        <div class="timeline">
          <div class="line hours"><span /><div><span v-for="h in HOURS" :key="h" :style="{ left: `${(h / 24) * 100}%` }">{{ String(h).padStart(2, '0') }}:00</span></div></div>
          <div v-for="t in data.timeline" :key="t.id" class="line">
            <RouterLink :to="`/tasks/${t.id}/logs`"><strong>{{ t.title }}</strong><span class="small">{{ ruleText(t) }}</span></RouterLink>
            <RunStrip :today="t.today" :label="`${t.title}今天的运行时刻`" />
          </div>
          <div class="now" aria-hidden="true"><i :style="{ left: dayPercent() }" /><b :style="now % 86400000 > 79200000 ? { right: `calc(100% - ${dayPercent()})` } : { left: dayPercent() }">现在 {{ clockText(now) }}</b></div>
        </div>
      </div>
    </section>

    <div class="bottom">
      <section class="card next" aria-labelledby="next">
        <h2 id="next">接下来运行</h2>
        <ol v-if="data.upcoming.length">
          <li v-for="u in data.upcoming" :key="u.id + u.time">
            <span class="when">{{ clockText(parse(u.time)!) }}</span>
            <span class="what"><RouterLink :to="`/tasks/${u.id}`">{{ u.title }}</RouterLink><small>{{ u.workers.join('、') }}</small></span>
            <small>{{ startOfDay(parse(u.time)!) === startOfDay(now) ? distanceText(parse(u.time)!) : momentText(parse(u.time)!).slice(0, -6) }}</small>
          </li>
        </ol>
        <p v-else class="none">没有正在运行的任务。</p>
      </section>

      <section class="card sea crabs" aria-labelledby="crabs">
        <div class="title"><h2 id="crabs">{{ data.nodes.length }} 个节点</h2><p>{{ nodeSummary(data.nodes) }}</p></div>
        <NodeCrabs :nodes="data.nodes" />
      </section>

      <section class="card fails" aria-labelledby="fails">
        <h2 id="fails">近 10 天失败次数</h2>
        <p class="small">共 {{ n(sum('failed')) }} 次，同期成功 {{ n(sum('success')) }} 次</p>
        <div class="bars" role="img" :aria-label="`近 10 天每天失败次数：${data.days.map((x) => x.failed).join('、')}`">
          <div v-for="(d, i) in data.days" :key="d.date" :title="`${dayOf(d.date)}日：失败 ${d.failed} 次，成功 ${d.success} 次`">
            <span :class="{ muted: !d.failed }">{{ d.failed }}</span>
            <i :class="{ zero: !d.failed, today: i === data.days.length - 1 }" :style="{ height: d.failed ? `${Math.max(4, (d.failed / highest) * 160)}px` : '2px' }" />
            <small>{{ dayOf(d.date) }}日</small>
          </div>
        </div>
      </section>
    </div>
  </template>
</template>

<style scoped>
.cards { list-style: none; margin: 10px 0 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fit, minmax(min(300px, 100%), 1fr)); gap: 20px 32px; }
.cards li { display: flex; flex-direction: column; align-items: flex-start; justify-content: space-between; gap: 10px; border-top: 2px solid var(--navy); padding-top: 12px; }
.cards strong { display: block; overflow-wrap: anywhere; }
.legend { display: flex; flex-wrap: wrap; gap: 20px; }
.legend span { display: flex; align-items: center; gap: 8px; }
.legend i { width: 3px; height: 16px; }
.legend .good { background: var(--good); }
.legend .bad { width: 4px; height: 20px; background: var(--bad); }
.timeline { min-width: 820px; position: relative; padding-top: 26px; }
.line { display: grid; grid-template-columns: 200px minmax(0, 1fr); align-items: center; border-top: 1px solid var(--line); }
.line.hours { border: 0; font-family: var(--num); font-size: 13px; font-weight: 600; color: var(--muted); }
.hours div { position: relative; height: 20px; }
.hours div span { position: absolute; }
.line > :first-child { position: sticky; left: 0; z-index: 1; background: #fff; align-self: stretch; }
.line a { color: var(--navy); text-decoration: none; padding: 5px 12px 5px 0; min-width: 0; }
.line a:hover strong { text-decoration: underline; }
.line strong, .line a span { display: block; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.line a span { font-size: 12px; }
.now { position: absolute; left: 200px; right: 0; top: 0; bottom: 0; pointer-events: none; }
.now i { position: absolute; top: 0; bottom: 0; width: 2px; background: var(--navy); }
.now b { position: absolute; top: 0; background: var(--yellow); font-family: var(--num); font-size: 13px; line-height: 22px; padding: 0 8px; white-space: nowrap; }
.bottom { display: flex; flex-wrap: wrap; gap: 20px; align-items: stretch; }
.next { flex: 1.2 1 400px; }
.next ol { list-style: none; margin: 8px 0 0; padding: 0; }
.next li { display: grid; grid-template-columns: 52px minmax(0, 1fr) auto; gap: 12px; align-items: baseline; padding: 8px 0; }
/* The very next one stands out */
.next li:first-child { padding: 8px 12px; margin: 0 -12px; border-radius: 7px; background: var(--pale); }
.next li:nth-child(n + 3) { border-top: 1px solid var(--line); }
.when { font-family: var(--num); font-size: 18px; line-height: 1.2; font-weight: 600; font-variant-numeric: tabular-nums; }
.what { overflow-wrap: anywhere; }
.what a { color: var(--navy); text-decoration: none; margin-right: 10px; }
.what small { display: inline-block; }
.what a:hover { text-decoration: underline; }
.next small { color: var(--muted); font-size: 13px; }
.none { margin-top: 12px; color: var(--muted); }
.crabs { flex: 1.35 1 440px; display: flex; flex-direction: column; justify-content: space-between; }
.crabs .title { padding: 20px 20px 0; }
.crabs .title p { margin-top: 4px; }
.fails { flex: 1 1 320px; display: flex; flex-direction: column; }
.fails p { margin-top: 4px; }
.bars { flex: 1 1 200px; display: grid; grid-template-columns: repeat(10, minmax(0, 1fr)); gap: 6px; align-items: end; padding-top: 16px; }
.bars > div { display: flex; flex-direction: column; align-items: center; gap: 4px; font-family: var(--num); font-weight: 600; }
.bars i { width: 100%; background: #f0b9b1; }
.bars i.today { background: var(--bad); }
.bars i.zero { background: var(--line); }
.bars small { font-size: 12px; color: var(--muted); white-space: nowrap; }
@media (max-width: 600px) {
  .line { grid-template-columns: 110px minmax(0, 1fr); }
  .now { left: 110px; }
}
</style>
