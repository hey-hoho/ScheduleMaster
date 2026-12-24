<script setup lang="ts">
import { computed, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, RunResult, TaskStatus, TaskType } from '../lib/api'
import { copy } from '../lib/feedback'
import { dayPercent, hasRunsToday, onceText, ruleText, typeText, useTaskActions, vShowNow } from '../lib/tasks'
import { clockText, distanceText, now, parse, spokenText } from '../lib/time'
import { useLoad } from '../lib/use'
import BackLink from '../ui/BackLink.vue'
import InlineAlert from '../ui/InlineAlert.vue'
import LoadState from '../ui/LoadState.vue'
import RunStrip from '../ui/RunStrip.vue'
import StatusTag from '../ui/StatusTag.vue'
import TrailBar from '../ui/TrailBar.vue'
import NotFoundPage from './NotFoundPage.vue'

const id = useRoute().params.id as string
const router = useRouter()
const { data, message, missing, reload } = useLoad(() => api.task(id), { every: 30_000 })
const actions = useTaskActions(() => reload(true))
const noteClosed = ref(false)

const HOURS = [0, 3, 6, 9, 12, 15, 18, 21]
const RESULT: Record<number, string> = { [RunResult.success]: '成功', [RunResult.failed]: '失败', [RunResult.conflict]: '互斥取消' }
const v = computed(() => data.value?.view)
const http = computed(() => v.value?.metaType === TaskType.http)
const lead = computed(() => {
  const t = v.value
  if (!t) return ''
  const next = parse(t.nextRun)
  const state = t.status === TaskStatus.paused ? '已暂停，恢复之前不会运行' : t.status === TaskStatus.stopped ? '已停止' : next === null ? '不会再运行' : `${distanceText(next)}${t.lastRun ? '再次' : '第一次'}运行`
  const rule = ruleText(t)
  const how = !t.runLoop ? rule : rule === '自定义规则' ? '按自定义规则运行' : `${rule}${/\d$/.test(rule) ? ' ' : ''}运行`
  return `${typeText(t.metaType)}，${how}，${state}`
})

// The page of a deleted task goes with it
const { remove: removeTask } = useTaskActions(() => router.push('/tasks'))
</script>

<template>
  <NotFoundPage v-if="missing" />
  <template v-else-if="!data || !v">
    <TrailBar :up="[['任务列表', '/tasks']]" at="任务详情" />
    <div class="head"><h1>任务详情</h1><BackLink to="/tasks" /></div>
    <section class="card"><LoadState :message="message" @retry="reload()" /></section>
  </template>
  <template v-else>
    <TrailBar :up="[['任务列表', '/tasks']]" :at="v.title" />
    <div class="head">
      <div><h1>{{ v.title }}</h1><p class="lead">{{ lead }}</p></div>
      <div class="row">
        <BackLink to="/tasks" />
        <RouterLink class="btn" :to="`/tasks/${id}/logs`">运行日志</RouterLink>
        <template v-if="v.status === TaskStatus.running">
          <button type="button" class="btn" @click="actions.pause(v)">暂停</button>
          <button type="button" class="btn primary" @click="actions.run(v)">立即运行</button>
        </template>
        <template v-else-if="v.status === TaskStatus.paused">
          <button type="button" class="btn" @click="actions.stop(v)">停止</button>
          <button type="button" class="btn primary" @click="actions.resume(v)">恢复</button>
        </template>
        <template v-else>
          <button type="button" class="btn" @click="removeTask(v)">删除</button>
          <RouterLink class="btn" :to="`/tasks/${id}/edit`">编辑</RouterLink>
          <button type="button" class="btn primary" @click="actions.start(v)">启动</button>
        </template>
      </div>
    </div>

    <InlineAlert v-if="v.status === TaskStatus.running && !noteClosed" title="任务正在运行，不能编辑" text="先停止任务，再修改设置。" closable @close="noteClosed = true">
      <button type="button" class="btn" @click="actions.stop(v)">停止任务</button>
    </InlineAlert>

    <section class="card">
      <div class="between"><h2>今天的运行时刻</h2><StatusTag of="task" :value="v.status" /></div>
      <div v-if="hasRunsToday(v.today)" v-show-now class="scroll">
        <div class="day">
          <div class="hours"><span v-for="h in HOURS" :key="h" :style="{ left: `${(h / 24) * 100}%` }">{{ String(h).padStart(2, '0') }}:00</span></div>
          <div class="strip"><RunStrip :today="v.today" :height="44" :label="`${v.title}今天的运行时刻`" /></div>
          <i :style="{ left: dayPercent() }" /><b :style="now % 86400000 > 79200000 ? { right: `calc(100% - ${dayPercent()})` } : { left: dayPercent() }">现在 {{ clockText(now) }}</b>
        </div>
      </div>
      <p v-else class="note">今天不运行。</p>
    </section>

    <div class="split">
      <div class="wide">
        <section class="card">
          <h2>任务设置</h2>
          <dl class="facts">
            <div><dt>运行规则</dt><dd>{{ ruleText(v) }}<span v-if="data.previous.length" class="small block">前置任务运行成功后也会运行</span></dd></div>
            <div v-if="v.runLoop"><dt>Cron 表达式</dt><dd class="cron">{{ v.cron }}</dd></div>
            <div v-else><dt>运行时间</dt><dd>{{ v.startDate ?? onceText(v) }}</dd></div>
            <template v-if="v.runLoop">
              <div><dt>开始时间</dt><dd>{{ v.startDate ?? '不限制' }}</dd></div>
              <div><dt>停止时间</dt><dd>{{ v.endDate ?? '不限制' }}</dd></div>
            </template>
            <template v-if="http">
              <div><dt>请求方式</dt><dd>{{ data.method }}</dd></div>
              <div><dt>数据格式</dt><dd>{{ data.contentType }}</dd></div>
              <div><dt>请求地址</dt><dd>{{ data.url }} <button type="button" class="link" @click="copy(data.url ?? '', '已复制请求地址')">复制</button></dd></div>
            </template>
            <template v-else>
              <div><dt>程序集名称</dt><dd>{{ data.assemblyName }}</dd></div>
              <div><dt>执行类名称</dt><dd>{{ data.className }}</dd></div>
            </template>
            <div><dt>备注</dt><dd>{{ data.remark || '无' }}</dd></div>
            <div><dt>创建人</dt><dd>{{ data.createUserName || '未知' }}</dd></div>
            <div><dt>创建时间</dt><dd>{{ data.createTime }}</dd></div>
          </dl>
          <template v-if="http && data.body"><h2 class="sub">数据内容</h2><pre tabindex="0">{{ data.body }}</pre></template>
        </section>
        <template v-for="[title, rows] in ([['自定义请求头', data.headers], ['表单数据', data.bodyParams], ['自定义参数', data.params]] as const)" :key="title">
          <section v-if="rows.length" class="card">
            <h2>{{ title }}</h2>
            <div class="scroll">
              <table class="table" style="min-width: 420px">
                <thead><tr><th scope="col" style="width: 30%">参数名称</th><th scope="col">参数值</th><th scope="col">备注</th></tr></thead>
                <tbody><tr v-for="(p, i) in rows" :key="i"><th scope="row">{{ p.key }}</th><td>{{ p.value }}</td><td>{{ p.remark }}</td></tr></tbody>
              </table>
            </div>
          </section>
        </template>
      </div>
      <div class="side">
        <section class="card">
          <h2>运行情况</h2>
          <div class="rows">
            <div><span>累计运行</span><span><strong class="total">{{ v.runCount.toLocaleString('en-US') }}</strong> 次</span></div>
            <div><span>上次运行</span><span v-if="v.lastRun">{{ spokenText(parse(v.lastRun)!) }}<template v-if="RESULT[v.lastResult ?? 0]">，<b :class="{ good: v.lastResult === RunResult.success, bad: v.lastResult === RunResult.failed }">{{ RESULT[v.lastResult ?? 0] }}</b></template></span><span v-else>从未运行</span></div>
            <div><span>下次运行</span><span>{{ v.nextRun ? spokenText(parse(v.nextRun)!) : '未安排' }}</span></div>
            <div><span>执行节点</span><span>{{ v.workers.join('、') || '没有执行节点' }}</span></div>
          </div>
        </section>
        <section class="card">
          <h2>通知与关联任务</h2>
          <dl class="facts">
            <div><dt>监护人</dt><dd>{{ data.keepers.map((x) => x.realName + (x.hasEmail ? '' : '（没有邮箱）')).join('、') || '没有设置' }}</dd></div>
            <div><dt>由这些任务触发</dt><dd><template v-if="!data.previous.length">没有前置任务</template><RouterLink v-for="x in data.previous" :key="x.id" class="block" :to="`/tasks/${x.id}`">{{ x.title }}</RouterLink></dd></div>
            <div><dt>运行成功后触发</dt><dd><template v-if="!data.nexts.length">不触发其他任务</template><RouterLink v-for="x in data.nexts" :key="x.id" class="block" :to="`/tasks/${x.id}`">{{ x.title }}</RouterLink></dd></div>
          </dl>
        </section>
      </div>
    </div>
  </template>
</template>

<style scoped>
.day { position: relative; min-width: 640px; margin-top: 8px; padding-top: 26px; }
.hours { position: relative; height: 20px; font-family: var(--num); font-size: 13px; font-weight: 600; color: var(--muted); }
.hours span { position: absolute; }
.strip { background: var(--page); margin-top: 6px; }
.day i { position: absolute; top: 0; bottom: 0; width: 2px; background: var(--navy); }
.day b { position: absolute; top: 0; background: var(--yellow); font-family: var(--num); font-size: 13px; line-height: 22px; padding: 0 8px; white-space: nowrap; }
.facts, .rows { margin-top: 6px; }
.facts .link { padding: 0 6px; }
.sub { margin: 16px 0 6px; }
.rows b { font-weight: 500; }
.rows .good { color: var(--good-text); }
.rows .bad { color: var(--danger); font-weight: 700; }
.total { font-family: var(--num); font-size: 18px; }
</style>
