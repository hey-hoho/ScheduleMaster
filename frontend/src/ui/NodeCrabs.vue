<script setup lang="ts">
import crab from '../assets/icon.png'
import { NodeStatus, type NodeView } from '../lib/api'
import { lostText } from '../lib/nodes'

/** The workers on the beach: a busy one sways, one that is gone lies on its back */
const props = defineProps<{ nodes: NodeView[]; large?: boolean }>()

const look = (n: NodeView) => (n.status === NodeStatus.offline ? 'offline' : n.busy ? 'busy' : '')
/** The more a worker does, the bigger its crab */
const size = (n: NodeView) => (n.busy ? 108 + Math.min(n.busy - 1, 3) * 10 : 100) + (props.large ? 18 : 0)

function text(n: NodeView) {
  if (n.status === NodeStatus.offline) return props.large && n.lastUpdate ? `已下线，${lostText(n).slice(n.name.length + 1)}` : '已下线'
  if (n.status === NodeStatus.idle) return props.large ? '空闲，启用后接收任务' : '空闲'
  if (n.status === NodeStatus.starting) return '启动中'
  if (n.status === NodeStatus.stopping) return '正在退出'
  if (n.status === NodeStatus.resting) return n.busy ? `正在休息，等 ${n.busy} 个任务结束` : '正在休息'
  return n.busy ? `在忙，${n.busy} 个任务` : '待命，没有任务在运行'
}
</script>

<template>
  <div class="beach">
    <div v-for="n in nodes" :key="n.name" class="spot">
      <img :src="crab" alt="" class="crab" :class="look(n)" :width="size(n)" :height="size(n)" />
      <div class="sand"><strong>{{ n.name }}</strong><span :class="{ lost: n.status === NodeStatus.offline }">{{ text(n) }}</span></div>
    </div>
    <div v-if="!nodes.length" class="spot"><div class="sand"><strong>还没有工作节点</strong><span>启动 worker 程序后会自动出现</span></div></div>
  </div>
</template>

<style scoped>
.beach { display: flex; flex-wrap: wrap; padding-top: 24px; }
.spot { flex: 1 1 130px; display: flex; flex-direction: column; align-items: center; justify-content: flex-end; text-align: center; min-width: 0; }
.sand { width: 100%; background: var(--sand); padding: 14px 8px 24px; min-height: 92px; overflow-wrap: anywhere; font-size: 13px; }
.sand strong { display: block; font-family: var(--num); font-size: 18px; font-weight: 600; }
.lost { color: #a32a10; font-weight: 700; }
</style>
