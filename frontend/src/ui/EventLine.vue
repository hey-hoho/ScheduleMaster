<script setup lang="ts">
export interface Event { time: string; title: string; text?: string; bad?: boolean; good?: boolean }
defineProps<{ events: Event[] }>()
</script>

<template>
  <ol>
    <li v-for="(e, i) in events" :key="i">
      <span class="num">{{ e.time }}</span>
      <span class="mark"><i :class="{ bad: e.bad, good: e.good }" /><i v-if="i < events.length - 1" class="rope" /></span>
      <div><span class="what" :class="{ bad: e.bad }">{{ e.title }}</span><span v-if="e.text" class="muted">{{ e.text }}</span></div>
    </li>
  </ol>
</template>

<style scoped>
ol { list-style: none; margin: 0; padding: 0; }
li { display: grid; grid-template-columns: minmax(70px, auto) 16px minmax(0, 1fr); gap: 12px; }
.mark { display: flex; flex-direction: column; align-items: center; }
.mark i { width: 10px; height: 10px; margin-top: 6px; border-radius: 50%; flex: none; background: var(--navy); }
.mark i.good { background: var(--good); }
.mark i.bad { background: var(--bad); }
.mark .rope { width: 2px; height: auto; margin: 0; border-radius: 0; flex: 1; background: var(--line-2); }
li > div { min-width: 0; padding-bottom: 12px; overflow-wrap: anywhere; }
.what.bad { color: var(--danger); font-weight: 700; }
div span { display: block; }
</style>
