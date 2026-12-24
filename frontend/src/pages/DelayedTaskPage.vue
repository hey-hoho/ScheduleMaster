<script setup lang="ts">
import { computed } from 'vue'
import { useRoute } from 'vue-router'
import crab from '../assets/icon.png'
import { api, DelayedStatus, LogCategory } from '../lib/api'
import { dueText, useDelayedActions } from '../lib/delayed'
import { splitLog } from '../lib/format'
import { clockText, dateText, durationText, parse } from '../lib/time'
import { useLoad } from '../lib/use'
import BackLink from '../ui/BackLink.vue'
import EventLine, { type Event } from '../ui/EventLine.vue'
import LoadState from '../ui/LoadState.vue'
import StatusTag from '../ui/StatusTag.vue'
import TrailBar from '../ui/TrailBar.vue'
import NotFoundPage from './NotFoundPage.vue'

const id = useRoute().params.id as string
const { data, message, missing, reload } = useLoad(() => api.delayedTask(id), { every: 5_000 })
const actions = useDelayedActions(() => { void reload(true); setTimeout(() => reload(true), 1500) })

const heading = computed(() => {
  const t = data.value
  if (!t) return ['', '']
  switch (t.status) {
    case DelayedStatus.failed: return [`回调失败，重试 ${t.retries} 次后停止`, '接口修好后，点“立即执行”再回调一次。']
    case DelayedStatus.done: return ['回调成功', `在 ${t.finishTime ?? t.executeTime ?? ''} 完成。`]
    case DelayedStatus.voided: return ['已经作废，不会回调', '需要时可以点“重置”，重新等待执行。']
    case DelayedStatus.created: return ['还没有交给节点', '点“重置”让节点开始等待，或者直接立即执行。']
    default: { const [time, note] = dueText(t, t.settings.absolute); return [time === '等待执行' ? time : `${time} 执行`, note ? `${note}。` : ''] }
  }
})

const events = computed<Event[]>(() => {
  const t = data.value
  if (!t) return []
  const day = t.createTime.slice(0, 10)
  const time = (text: string) => { const x = parse(text)!; return dateText(x) === day ? clockText(x, true) : `${dateText(x).slice(5)} ${clockText(x)}` }
  return [
    { time: time(t.createTime), title: '任务创建', text: `延迟 ${t.delayTimeSpan} 秒` },
    ...t.logs.map((log) => {
      const [title, why] = splitLog(log.message)
      return { time: time(log.time), title, text: [log.node && `节点 ${log.node}`, why].filter(Boolean).join('，'), bad: log.category === LogCategory.error, good: /执行成功。?$/.test(title) }
    }),
  ]
})
</script>

<template>
  <NotFoundPage v-if="missing" />
  <template v-else-if="!data"><TrailBar :up="[['延时任务', '/delayed']]" at="延时任务详情" /><div class="head"><h1>延时任务详情</h1><BackLink to="/delayed" /></div><section class="card"><LoadState :message="message" @retry="reload()" /></section></template>
  <template v-else>
    <TrailBar :up="[['延时任务', '/delayed']]" :at="data.topic" />
    <div class="head">
      <div><h1>{{ data.topic }}</h1><p class="lead">业务关键字 {{ data.contentKey }}，来自{{ data.sourceApp }}</p></div>
      <div class="row">
        <BackLink to="/delayed" />
        <button v-if="data.status === DelayedStatus.ready || data.status === DelayedStatus.created" type="button" class="btn" @click="actions.void(data)">作废</button>
        <button v-if="data.status !== DelayedStatus.ready" type="button" class="btn" @click="actions.reset(data)">重置</button>
        <button v-if="data.status !== DelayedStatus.voided && data.status !== DelayedStatus.done" type="button" class="btn primary" @click="actions.execute(data)">立即执行</button>
      </div>
    </div>
    <div class="split">
      <section class="card main">
        <div class="title"><img :src="crab" alt="" class="crab" :class="{ failed: data.status === DelayedStatus.failed, offline: data.status === DelayedStatus.voided }" width="56" height="56" /><div><h2>{{ heading[0] }}</h2><p>{{ heading[1] }}</p></div></div>
        <EventLine :events="events" />
      </section>
      <div class="side">
        <section class="card">
          <div class="between"><h2>任务信息</h2><StatusTag of="delayed" :value="data.status" /></div>
          <dl class="facts">
            <div><dt>延迟相对时间</dt><dd>{{ data.delayTimeSpan }} 秒<template v-if="durationText(data.delayTimeSpan) !== `${data.delayTimeSpan} 秒`">（{{ durationText(data.delayTimeSpan) }}）</template></dd></div>
            <div><dt>延迟绝对时间</dt><dd>{{ data.delayAbsoluteTime }}</dd></div>
            <div><dt>最后执行时间</dt><dd>{{ data.executeTime ?? '还没有执行' }}</dd></div>
            <div><dt>执行成功时间</dt><dd>{{ data.finishTime ?? '还没有成功' }}</dd></div>
            <div><dt>重试次数</dt><dd>{{ data.retries }}</dd></div>
            <div><dt>创建人</dt><dd>{{ data.createUserName || data.sourceApp }}</dd></div>
            <div><dt>执行节点</dt><dd>{{ data.workers.join('、') }}</dd></div>
            <div><dt>数据格式</dt><dd>{{ data.notifyDataType }}</dd></div>
            <div class="full"><dt>回调地址</dt><dd>{{ data.notifyUrl }}</dd></div>
            <div class="full"><dt>回调参数</dt><dd class="body">{{ data.notifyBody }}</dd></div>
            <div v-if="data.remark" class="full"><dt>备注</dt><dd>{{ data.remark }}</dd></div>
          </dl>
        </section>
      </div>
    </div>
  </template>
</template>

<style scoped>
.main { flex: 1.25 1 540px; }
.title { display: flex; gap: 14px; align-items: center; padding-bottom: 16px; }
.title img { flex: none; }
.title h2 { font-size: 18px; line-height: 1.35; }
.title p { margin-top: 2px; }
.facts { margin-top: 8px; grid-template-columns: repeat(auto-fit, minmax(min(150px, 100%), 1fr)); }
.full { grid-column: 1 / -1; }
.body { font-family: Consolas, monospace; font-size: 13px; white-space: pre-wrap; }
</style>
