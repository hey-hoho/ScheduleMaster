<script setup lang="ts">
import { computed, watch } from 'vue'
import { api, type Log } from '../lib/api'
import { ask, copy } from '../lib/feedback'
import { LOG_TABS, valueOf, when } from '../lib/format'
import { dateText, DAY, parse } from '../lib/time'
import { useLoad, useQuery } from '../lib/use'
import EmptyState from '../ui/EmptyState.vue'
import LoadState from '../ui/LoadState.vue'
import PagerBar from '../ui/PagerBar.vue'
import StatusTag from '../ui/StatusTag.vue'

const { query, set, clear } = useQuery({ category: '', task: '', from: '', to: '', page: '1', size: '20' })
const { data, message, reload } = useLoad(() => api.logs({
  category: query.category === '' ? '' : Number(query.category), taskId: query.task, from: query.from,
  // The day that was chosen as the end counts too
  to: query.to && dateText(parse(query.to)! + DAY), page: Number(query.page), size: Number(query.size),
}))
const options = useLoad(api.taskOptions)
watch(query, () => reload())
const filtered = computed(() => !!(query.category || query.task || query.from || query.to))

async function enlarge(log: Log) {
  const text = `${log.message}\n${log.stackTrace ?? ''}`.trim()
  if (await ask({ title: '堆栈信息', width: '820px', pre: text, cancel: '关闭', ok: '复制内容' })) await copy(text, '已复制堆栈信息')
}
</script>

<template>
  <div class="head"><h1>系统日志</h1><RouterLink class="btn" to="/logs/clear">清理日志</RouterLink></div>
  <section class="card" aria-label="日志列表">
    <div class="filters">
      <div class="tabs" role="group" aria-label="按类型筛选"><button v-for="[value, text] in LOG_TABS" :key="value" type="button" class="tab" :aria-pressed="query.category === value" @click="set({ category: value })">{{ text }}</button></div>
      <label>任务<select class="input" style="width: 180px" :value="query.task" @change="set({ task: valueOf($event) })"><option value="">全部任务</option><option v-for="t in options.data.value?.tasks" :key="t.id" :value="t.id">{{ t.title }}</option></select></label>
      <label>从<input class="input" type="date" :value="query.from" :max="query.to || undefined" @change="set({ from: valueOf($event) })" /></label>
      <label>到<input class="input" type="date" :value="query.to" :min="query.from || undefined" @change="set({ to: valueOf($event) })" /></label>
      <button type="button" class="btn" :aria-disabled="!data && !message" @click="reload(true)">刷新</button>
    </div>
    <LoadState v-if="message || !data" :message="message" title="日志加载失败" @retry="reload()" />
    <EmptyState v-else-if="!data.rows.length" title="没有符合条件的日志" :text="filtered ? '换个条件，或者清空筛选条件再试。' : '任务运行后，这里会有记录。'"><button v-if="filtered" type="button" class="btn" @click="clear">清空筛选条件</button></EmptyState>
    <template v-else>
      <div class="scroll">
        <table class="table" style="min-width: 880px">
          <thead><tr><th scope="col" style="width: 13%">生成时间</th><th scope="col" style="width: 9%">类型</th><th scope="col" style="width: 10%">节点</th><th scope="col" style="width: 68%">内容</th></tr></thead>
          <tbody>
            <tr v-for="log in data.rows" :key="log.id">
              <td><span class="num" :title="log.time">{{ when(log.time) }}</span></td>
              <td><StatusTag of="log" :value="log.category" /></td>
              <td>{{ log.node }}</td>
              <td>
                {{ log.message }}
                <details v-if="log.stackTrace"><summary>查看堆栈</summary><pre tabindex="0">{{ log.stackTrace }}</pre><button type="button" class="link" @click="enlarge(log)">放大查看</button></details>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <PagerBar :total="data.total" :more="data.more" :page="Number(query.page)" :size="Number(query.size)" @change="(page, size) => set({ page: String(page), size: String(size) })" />
    </template>
  </section>
</template>

<style scoped>
td { vertical-align: top !important; }
summary { color: var(--link); font-size: 13px; padding: 4px 0; }
pre { max-height: 240px; overflow: auto; white-space: pre-wrap; }
</style>
