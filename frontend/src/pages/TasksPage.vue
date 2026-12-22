<script setup lang="ts">
import { computed, watch } from 'vue'
import { api, TaskStatus } from '../lib/api'
import { dayPercent, failedLast, hasRunsToday, nextText, onceText, ruleText, typeText, useTaskActions } from '../lib/tasks'
import { momentText, parse } from '../lib/time'
import { useLoad, useQuery, useTyped } from '../lib/use'
import EmptyState from '../ui/EmptyState.vue'
import LoadState from '../ui/LoadState.vue'
import PagerBar from '../ui/PagerBar.vue'
import RunStrip from '../ui/RunStrip.vue'
import StatusTag from '../ui/StatusTag.vue'

const { query, set, clear } = useQuery({ tab: 'all', title: '', worker: '', mine: '', page: '1', size: '20' })
const title = useTyped(() => query.title, (value) => set({ title: value }))
const { data, message, reload } = useLoad(
  () => api.tasks({ ...query, mine: query.mine === '1', page: Number(query.page), size: Number(query.size) }), { every: 30_000 })
const options = useLoad(api.taskOptions)
const actions = useTaskActions(() => reload(true))

watch(query, () => reload())
// The last row of the last page may have been deleted
watch(data, (page) => { if (page && !page.rows.length && page.total && query.page !== '1') set({ page: String(Math.ceil(page.total / Number(query.size))) }) })

const TABS = [['all', '全部'], ['failed', '上次失败'], ['running', '运行中'], ['paused', '已暂停'], ['stopped', '已停止']] as const
const filtered = computed(() => !!(query.title || query.worker || query.mine) || query.tab !== 'all')
const heading = computed(() => {
  const counts = data.value?.counts
  if (!counts) return '任务列表'
  return `${counts.all} 个任务${counts.failed ? `，${counts.failed} 个上次没跑成功` : ''}`
})
</script>

<template>
  <div class="head">
    <h1>{{ heading }}</h1>
    <RouterLink class="btn cta" to="/tasks/new">创建任务</RouterLink>
  </div>

  <section class="card" aria-label="任务列表">
    <div class="filters">
      <div class="tabs" role="group" aria-label="按状态筛选">
        <button v-for="[key, text] in TABS" :key="key" type="button" class="tab" :aria-pressed="query.tab === key" @click="set({ tab: key })">
          {{ text }} <span>{{ data?.counts[key] ?? '' }}</span>
        </button>
      </div>
      <label class="check"><input type="checkbox" :checked="query.mine === '1'" @change="set({ mine: query.mine === '1' ? '' : '1' })" />只看我监护的</label>
      <label>任务名称<input v-model="title" class="input" type="search" style="width: 200px" /></label>
      <label>节点<select class="input" style="width: 140px" :value="query.worker" @change="set({ worker: ($event.target as HTMLSelectElement).value })">
        <option value="">全部节点</option>
        <option v-for="w in options.data.value?.workers" :key="w.name">{{ w.name }}</option>
      </select></label>
    </div>

    <LoadState v-if="message || !data" :message="message" title="列表加载失败" @retry="reload()" />
    <EmptyState v-else-if="!data.rows.length && filtered" title="没有符合条件的任务" text="换个关键字，或者清空筛选条件再试。">
      <button type="button" class="btn" @click="clear">清空筛选条件</button>
    </EmptyState>
    <EmptyState v-else-if="!data.rows.length" title="还没有任务" text="创建一个任务，让它在该跑的时候跑。">
      <RouterLink class="btn cta" to="/tasks/new">创建任务</RouterLink>
    </EmptyState>
    <template v-else>
      <div class="scroll">
        <table class="table" style="min-width: 1180px">
          <thead>
            <tr>
              <th scope="col" style="width: 15%">任务</th><th scope="col" style="width: 13%">运行规则</th><th scope="col" style="width: 20%">今天 00:00 至 24:00</th>
              <th scope="col" style="width: 9%">上次运行</th><th scope="col" style="width: 9%">下次运行</th><th scope="col" class="right" style="width: 7%">运行次数</th>
              <th scope="col" style="width: 8%">状态</th><th scope="col" class="right" style="width: 19%">操作</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="t in data.rows" :key="t.id">
              <th scope="row"><RouterLink class="name" :to="`/tasks/${t.id}`">{{ t.title }}</RouterLink><span class="small">{{ typeText(t.metaType) }}，{{ t.workers.join('、') || '没有执行节点' }}</span></th>
              <td><span class="block">{{ ruleText(t) }}</span><span class="small" :class="{ cron: t.runLoop }">{{ t.runLoop ? t.cron : onceText(t) }}</span></td>
              <td>
                <div v-if="hasRunsToday(t.today)" class="strip"><RunStrip dense :today="t.today" :height="34" :label="`${t.title}今天的运行时刻`" /><i :style="{ left: dayPercent() }" /></div>
                <span v-else class="muted">今天不运行</span>
              </td>
              <td>
                <span class="num" :class="{ never: !t.lastRun }">{{ t.lastRun ? momentText(parse(t.lastRun)!) : '从未运行' }}</span>
                <RouterLink v-if="failedLast(t)" class="failed" :to="`/tasks/${t.id}/logs`">失败，看原因</RouterLink>
              </td>
              <td><span class="num">{{ nextText(t)[0] }}</span><span class="small block">{{ nextText(t)[1] }}</span></td>
              <td class="right"><span class="num">{{ t.runCount.toLocaleString('en-US') }}</span></td>
              <td><StatusTag of="task" :value="t.status" /></td>
              <td>
                <div class="actions">
                  <RouterLink class="link" :to="`/tasks/${t.id}/logs`">日志</RouterLink>
                  <template v-if="t.status === TaskStatus.running">
                    <button type="button" class="link" @click="actions.run(t)">立即运行</button>
                    <button type="button" class="link" @click="actions.pause(t)">暂停</button>
                  </template>
                  <button v-if="t.status === TaskStatus.paused" type="button" class="link" @click="actions.resume(t)">恢复</button>
                  <button v-if="t.status !== TaskStatus.stopped" type="button" class="link danger" @click="actions.stop(t)">停止</button>
                  <template v-else>
                    <RouterLink class="link" :to="`/tasks/${t.id}/edit`">编辑</RouterLink>
                    <button type="button" class="link" @click="actions.start(t)">启动</button>
                    <button type="button" class="link danger" @click="actions.remove(t)">删除</button>
                  </template>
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
.card { padding-top: 20px; }
.strip { position: relative; background: var(--page); }
.strip i { position: absolute; top: -4px; bottom: -4px; width: 3px; background: var(--yellow); outline: 1px solid var(--navy); }
.failed { display: block; color: var(--danger); font-size: 13px; font-weight: 700; }
.never { font-weight: 500; color: var(--muted); }
</style>
