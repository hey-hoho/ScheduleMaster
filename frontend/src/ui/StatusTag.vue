<script lang="ts">
const CHECK = 'M2 7l1.4-1.4L6 8.2l5-5L12.4 4.6 6 11z'
const CROSS = 'M3 2l4 4 4-4 1 1-4 4 4 4-1 1-4-4-4 4-1-1 4-4-4-4z'
const PLAY = 'M3 2l8 5-8 5z'
const CLOCK = 'M7 1a6 6 0 100 12A6 6 0 007 1zM6 3.5h2V7l2.5 1.5-1 1.6L6 8z'
const DASH = 'M2 6h10v2H2z'
const DOT = 'M7 2a5 5 0 100 10A5 5 0 007 2z'
const BLUE = 'var(--link)', GREY = 'var(--muted)', AMBER = 'var(--warn)', RED = 'var(--danger)', GREEN = 'var(--good-text)', NAVY = 'var(--navy)'

type Look = readonly [text: string, colour: string, path: string]
/** Every status has a colour, a shape and a word, by the number the API uses */
const LOOKS = {
  task: { 0: ['已停止', GREY, 'M3 3h8v8H3z'], 1: ['运行中', BLUE, PLAY], 2: ['已暂停', AMBER, 'M3 2h3v10H3zM8 2h3v10H8z'] },
  run: { 0: ['正在运行', NAVY, CLOCK], 1: ['运行成功', GREEN, CHECK], 2: ['运行失败', RED, CROSS], 3: ['互斥取消', GREY, DASH], 4: ['错过', AMBER, CLOCK] },
  delayed: { 0: ['已作废', GREY, DASH], 1: ['已创建', GREY, DOT], 2: ['已就绪', BLUE, CLOCK], 3: ['已完成', GREEN, CHECK], 4: ['异常', RED, CROSS] },
  node: { 0: ['下线', RED, CROSS], 1: ['空闲', GREY, DOT], 2: ['运行中', BLUE, PLAY], 3: ['正在退出', AMBER, DASH], 4: ['启动中', NAVY, CLOCK], 5: ['正在休息', AMBER, CLOCK] },
  log: { 1: ['信息', BLUE, 'M6 6h2v6H6zM6 2h2v2H6z'], 2: ['警告', AMBER, 'M7 1l6 12H1zM6.2 5h1.6v4H6.2zM6.2 10h1.6v1.5H6.2z'], 3: ['异常', RED, CROSS] },
  user: { 0: ['已锁定', AMBER, 'M4 6V4a3 3 0 016 0v2h1v7H3V6zM5.5 6h3V4a1.5 1.5 0 00-3 0z'], 1: ['有效', GREEN, CHECK] },
} as const satisfies Record<string, Record<number, Look>>
export type StatusSet = keyof typeof LOOKS
</script>

<script setup lang="ts">
import { computed } from 'vue'

const props = defineProps<{ of: StatusSet; value: number }>()
const look = computed<Look>(() => (LOOKS[props.of] as Record<number, Look>)[props.value] ?? ['未知', GREY, DOT])
</script>

<template>
  <span class="status" :class="{ bad: look[1] === RED }" :style="{ color: look[1] }">
    <svg width="14" height="14" viewBox="0 0 14 14" aria-hidden="true"><path :d="look[2]" fill="currentColor" fill-rule="evenodd" /></svg>{{ look[0] }}
  </span>
</template>

<style scoped>
.status { display: inline-flex; align-items: center; gap: 6px; font-weight: 500; white-space: nowrap; }
.bad { font-weight: 700; }
</style>
