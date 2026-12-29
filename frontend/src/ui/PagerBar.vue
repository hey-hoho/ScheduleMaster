<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'

const props = defineProps<{ total: number; page: number; size: number; more?: boolean }>()
const emit = defineEmits<{ change: [page: number, size: number] }>()

const last = computed(() => Math.max(1, Math.ceil(props.total / props.size)))
const from = computed(() => (props.total ? (props.page - 1) * props.size + 1 : 0))
const to = computed(() => Math.min(props.page * props.size, props.total))
/**
 * Everything stays in one row. What does not fit goes, the least useful first:
 * 1 the range, 2 two of the page numbers, 3 all of them, 4 the field to jump, 5 the words, 6 the number of rows
 */
const level = ref(0)
const bar = ref<HTMLElement>()
async function fit() {
  level.value = 0
  await nextTick()
  while (bar.value && level.value < 6 && bar.value.scrollWidth > bar.value.clientWidth) {
    level.value++
    await nextTick()
  }
}
let width = 0
const watcher = new ResizeObserver(() => {
  const now = bar.value?.clientWidth ?? 0
  if (now !== width) { width = now; void fit() }
})
onMounted(() => {
  watcher.observe(bar.value!)
  // The numbers may get wider or narrower with their own font
  void document.fonts.ready.then(fit)
})
onBeforeUnmount(() => watcher.disconnect())
watch(() => [props.total, props.page, props.size, props.more], fit)

/** The pages around the current one, and the last one */
const pages = computed(() => {
  const around = level.value < 2 ? 2 : 1
  const count = 2 * around + 1
  const first = Math.max(1, Math.min(props.page - around, last.value - count + 1))
  const list: (number | '…')[] = []
  for (let p = first; p < first + count && p <= last.value; p++) list.push(p)
  if (first + count - 1 < last.value) list.push(...(first + count < last.value ? ['…' as const] : []), last.value)
  return list
})

const jump = ref('')
function go(page: number) {
  jump.value = ''
  if (page >= 1 && page !== props.page) emit('change', Math.min(page, last.value), props.size)
}
</script>

<template>
  <nav ref="bar" class="pager" aria-label="分页">
    <span class="about"><template v-if="level < 1">第 {{ from.toLocaleString() }} 到 {{ to.toLocaleString() }} 条，</template>共 {{ total.toLocaleString() }} 条{{ more ? '以上' : '' }}</span>
    <label v-if="level < 6"><template v-if="level < 5">每页</template>
      <select :value="size" :aria-label="level < 5 ? undefined : '每页条数'" @change="emit('change', 1, Number(($event.target as HTMLSelectElement).value))">
        <option v-for="n in [10, 20, 50, 100]" :key="n">{{ n }}</option>
      </select>
      <template v-if="level < 5">条</template></label>
    <div class="pages">
      <button type="button" aria-label="上一页" :disabled="page <= 1" @click="go(page - 1)">{{ level < 5 ? '上一页' : '‹' }}</button>
      <template v-if="level < 3">
        <template v-for="p in pages" :key="p">
          <span v-if="p === '…'">…</span>
          <button v-else type="button" :aria-current="p === page ? 'page' : undefined" :aria-label="`第 ${p} 页`" @click="go(p)">{{ p }}</button>
        </template>
      </template>
      <span v-else class="short">{{ page.toLocaleString() }} / {{ last.toLocaleString() }}</span>
      <button type="button" aria-label="下一页" :disabled="page >= last" @click="go(page + 1)">{{ level < 5 ? '下一页' : '›' }}</button>
    </div>
    <label v-if="last > 6 && level < 4">跳到
      <input v-model="jump" type="text" inputmode="numeric" @keydown.enter.prevent="go(Math.floor(Number(jump)))" />页</label>
  </nav>
</template>

<style scoped>
.pager { --size: 32px; display: flex; align-items: center; gap: 16px; padding-top: 12px; color: var(--muted); white-space: nowrap; overflow-x: clip; }
.pager > * { flex: none; }
/* The free space is after the count */
.about { margin-right: auto; }
.pages { display: flex; align-items: center; gap: 6px; }
.short { padding: 0 4px; font-family: var(--num); font-weight: 600; }
label { display: flex; align-items: center; gap: 6px; }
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
@media (max-width: 600px) { .pager { --size: 40px; gap: 10px; } }
</style>
