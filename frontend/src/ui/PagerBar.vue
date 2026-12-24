<script setup lang="ts">
import { computed, ref } from 'vue'

const props = defineProps<{ total: number; page: number; size: number; more?: boolean }>()
const emit = defineEmits<{ change: [page: number, size: number] }>()

const last = computed(() => Math.max(1, Math.ceil(props.total / props.size)))
const from = computed(() => (props.total ? (props.page - 1) * props.size + 1 : 0))
const to = computed(() => Math.min(props.page * props.size, props.total))
/** The pages around the current one, and the last one */
const pages = computed(() => {
  const first = Math.max(1, Math.min(props.page - 2, last.value - 4))
  const list: (number | '…')[] = []
  for (let p = first; p < first + 5 && p <= last.value; p++) list.push(p)
  if (first + 4 < last.value) list.push(...(first + 5 < last.value ? ['…' as const] : []), last.value)
  return list
})

const jump = ref('')
function go(page: number) {
  jump.value = ''
  if (page >= 1 && page !== props.page) emit('change', Math.min(page, last.value), props.size)
}
</script>

<template>
  <nav class="pager" aria-label="分页">
    <div class="about">
      <span><span class="range">第 {{ from.toLocaleString() }} 到 {{ to.toLocaleString() }} 条，</span>共 {{ total.toLocaleString() }} 条{{ more ? '以上' : '' }}</span>
      <label>每页
        <select :value="size" @change="emit('change', 1, Number(($event.target as HTMLSelectElement).value))">
          <option v-for="n in [10, 20, 50, 100]" :key="n">{{ n }}</option>
        </select>
        条</label>
    </div>
    <div class="turn">
      <div class="pages">
        <button type="button" :disabled="page <= 1" @click="go(page - 1)">上一页</button>
        <template v-for="p in pages" :key="p">
          <span v-if="p === '…'" class="number">…</span>
          <button v-else type="button" class="number" :aria-current="p === page ? 'page' : undefined" :aria-label="`第 ${p} 页`" @click="go(p)">{{ p }}</button>
        </template>
        <span class="short">{{ page.toLocaleString() }} / {{ last.toLocaleString() }}</span>
        <button type="button" :disabled="page >= last" @click="go(page + 1)">下一页</button>
      </div>
      <label v-if="last > 6" class="jump">跳到
        <input v-model="jump" type="text" inputmode="numeric" @keydown.enter.prevent="go(Math.floor(Number(jump)))" />页</label>
    </div>
  </nav>
</template>

<style scoped>
.pager { --size: 32px; display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 12px 16px; padding-top: 12px; color: var(--muted); }
/* In one row when there is room, with the free space after the count. Otherwise two rows that both reach from edge to edge. */
.about, .turn { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 8px 16px; }
.about { flex: 999 1 auto; }
.turn { flex: 1 1 auto; }
.pages { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; }
.short { display: none; padding: 0 8px; font-family: var(--num); font-weight: 600; }
label { display: flex; align-items: center; gap: 6px; white-space: nowrap; }
select, input { height: var(--size); border: 1px solid var(--field); border-radius: 7px; padding: 0 6px; background: #fff; }
input { width: 52px; text-align: center; }
button {
  min-width: var(--size); height: var(--size); padding: 0 10px; border: 1px solid var(--line-2); border-radius: 7px; background: #fff;
  color: var(--navy); font-family: var(--num); font-weight: 600;
}
button:hover:enabled { background: #f6f8fc; }
button[aria-current] { background: var(--navy); border-color: var(--navy); color: #fff; }
button[aria-current]:hover { background: var(--navy); }
button:disabled { background: var(--page); border-color: var(--page); color: var(--muted); cursor: default; }
/* A phone has no room for the numbers and the range */
@media (max-width: 600px) {
  .pager { --size: 40px; }
  .number, .range, .jump { display: none; }
  .short { display: inline; }
  .pages { flex: 1; justify-content: space-between; }
}
</style>
