<script setup lang="ts">
import { NodeStatus, type WorkerOption } from '../lib/api'

defineProps<{ workers: WorkerOption[] }>()
const chosen = defineModel<string[]>({ required: true })
const NOTE: Record<number, string> = { [NodeStatus.offline]: '（下线）', [NodeStatus.idle]: '（空闲）', [NodeStatus.stopping]: '（正在退出）', [NodeStatus.starting]: '（启动中）', [NodeStatus.resting]: '（正在休息）' }
</script>

<template>
  <div class="pills">
    <label v-for="w in workers" :key="w.name" class="check"><input v-model="chosen" type="checkbox" :value="w.name" /><span>{{ w.name }}<span class="small">{{ NOTE[w.status] }}</span></span></label>
    <p v-if="!workers.length">还没有工作节点，先启动一个 worker 程序，它会自动出现在这里。</p>
  </div>
</template>
