<script setup lang="ts">
import { computed, ref } from 'vue'
import { api, NodeStatus, type NodeView } from '../lib/api'
import { when } from '../lib/format'
import { lostText, nodeSummary, useNodeActions } from '../lib/nodes'
import { fullText, now, parse, spanText } from '../lib/time'
import { useLoad } from '../lib/use'
import EmptyState from '../ui/EmptyState.vue'
import InlineAlert from '../ui/InlineAlert.vue'
import LoadState from '../ui/LoadState.vue'
import NodeCrabs from '../ui/NodeCrabs.vue'
import StatusTag from '../ui/StatusTag.vue'

const { data, message, reload } = useLoad(api.nodes, { every: 15_000 })
const actions = useNodeActions(() => reload(true))
const search = ref('')
const workers = computed(() => (data.value ?? []).filter((x) => x.type === 'worker'))
const lost = computed(() => workers.value.filter((x) => x.status === NodeStatus.offline && x.lastUpdate))
const rows = computed(() => {
  const text = search.value.trim().toLowerCase()
  return (data.value ?? []).filter((x) => [x.name, x.machineId ?? '', x.machine ?? '', `${x.protocol}://${x.host}`].some((y) => y.toLowerCase().includes(text)))
})
/** The id is long, and its start is enough to tell machines apart. The whole one is in the tip. */
const hostId = (n: NodeView) => (n.machineId ?? n.machine)?.slice(0, 12) || '-'
const uptime = (n: NodeView) => { const from = parse(n.startTime); return from === null ? '-' : spanText(now.value - from) }
const since = (n: NodeView) => { const from = parse(n.startTime); return from === null ? undefined : `${fullText(from)} 启动` }
</script>

<template>
  <div class="head"><div><h1>节点管理</h1><p class="lead">要增加节点，在新机器上启动 worker 程序，它会自动出现在这里。</p></div></div>
  <section v-if="!data" class="card"><LoadState :message="message" title="节点加载失败" @retry="reload()" /></section>
  <template v-else>
    <InlineAlert v-for="n in lost.slice(0, 3)" :key="n.name" kind="warn" :title="lostText(n)" text="它的任务锁会自动回收。程序恢复后，节点会自动重新上线。" />
    <section class="card sea" aria-labelledby="workers"><div class="title"><h2 id="workers">{{ workers.length }} 个工作节点</h2><p>{{ nodeSummary(workers) }}</p></div><NodeCrabs :nodes="workers" large /></section>
    <section class="card" aria-labelledby="all">
      <div class="between top"><h2 id="all">全部节点</h2><label>查找<input v-model="search" class="input" type="search" placeholder="节点名、主机 ID 或主机地址" /></label></div>
      <EmptyState v-if="!rows.length" title="没有符合条件的节点" text="换个关键字，或者清空筛选条件再试。"><button type="button" class="btn" @click="search = ''">清空筛选条件</button></EmptyState>
      <div v-else class="scroll">
        <table class="table" style="min-width: 1160px">
          <thead><tr><th scope="col" style="width: 11%">节点</th><th scope="col" style="width: 11%">主机 ID</th><th scope="col" style="width: 17%">主机地址</th><th scope="col" style="width: 10%">最近心跳</th><th scope="col" style="width: 11%">在线时间</th><th scope="col" class="right" style="width: 7%" title="已启动和暂停的任务">任务数</th><th scope="col" class="right" style="width: 6%">权重</th><th scope="col" class="right" style="width: 8%">任务并发量</th><th scope="col" style="width: 7%">状态</th><th scope="col" class="right" style="width: 12%">操作</th></tr></thead>
          <tbody>
            <tr v-for="n in rows" :key="n.name">
              <th scope="row"><strong class="name">{{ n.name }}</strong><span class="small">{{ n.type === 'master' ? '主节点' : '工作节点' }}</span></th>
              <td><span class="num" :title="[n.machineId, n.machine && `主机名 ${n.machine}`].filter(Boolean).join('，')">{{ hostId(n) }}</span></td><td>{{ n.protocol }}://{{ n.host }}</td><td><span class="num">{{ when(n.lastUpdate, '-') }}</span></td>
              <td><span :title="since(n)">{{ uptime(n) }}</span></td><td class="right"><span class="num">{{ n.type === 'master' ? '-' : n.tasks }}</span></td>
              <td class="right"><span class="num">{{ n.type === 'master' ? '-' : n.priority }}</span></td><td class="right"><span class="num">{{ n.type === 'master' ? '-' : n.maxConcurrency }}</span></td>
              <td><StatusTag of="node" :value="n.status" /></td>
              <td>
                <div class="actions">
                  <template v-if="n.type === 'worker'">
                    <RouterLink class="link" :to="{ path: '/nodes/edit', query: { name: n.name } }">编辑</RouterLink>
                    <template v-if="n.status !== NodeStatus.stopping">
                      <button v-if="n.enabled" type="button" class="link" @click="actions.rest(n.name)">休息</button>
                      <button v-else type="button" class="link" @click="actions.enable(n.name)">启用</button>
                    </template>
                    <button v-if="n.status === NodeStatus.offline" type="button" class="link danger" @click="actions.remove(n.name)">删除</button>
                  </template>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <p v-if="rows.length" class="muted foot">共 {{ rows.length }} 个节点</p>
    </section>
  </template>
</template>

<style scoped>
.title { padding: 20px 20px 0; }
.title p { margin-top: 4px; }
.top { padding-bottom: 12px; }
.top label { display: flex; align-items: center; gap: 8px; color: var(--muted); white-space: nowrap; max-width: 100%; }
.top .input { width: 260px; height: var(--button); }
.foot { padding-top: 12px; }
</style>
