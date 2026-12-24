<script setup lang="ts">
import { computed, reactive, ref, shallowRef, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, NodeStatus, SLOT_MINUTES, TaskStatus, TaskType, type CronPreview, type PackageInfo, type TaskForm, type TaskOptions } from '../lib/api'
import { describeCron, MINUTE_STEPS, toCron, toPlan, type Plan, type RunMode } from '../lib/cron'
import { drop, messageOf, progress, toast } from '../lib/feedback'
import { waitingText } from '../lib/tasks'
import { clockText, dateText, DAY, distanceText, fromInput, fullText, now, parse, parts, startOfDay, toInput } from '../lib/time'
import { useErrors, useLoad, useUnsaved } from '../lib/use'
import BackLink from '../ui/BackLink.vue'
import EmptyState from '../ui/EmptyState.vue'
import FormField from '../ui/FormField.vue'
import KindIcon from '../ui/KindIcon.vue'
import LoadState from '../ui/LoadState.vue'
import ParamRows from '../ui/ParamRows.vue'
import TrailBar from '../ui/TrailBar.vue'
import WorkerChecks from '../ui/WorkerChecks.vue'
import NotFoundPage from './NotFoundPage.vue'

const FORM_TYPE = 'application/x-www-form-urlencoded'
const JSON_TYPE = 'application/json'
const id = useRoute().params.id as string | undefined
const router = useRouter()

const tomorrow = startOfDay(now.value) + DAY
const plan = reactive<Plan>({ mode: 'daily', every: 5, minute: 0, time: '10:00', weekday: 1 })
const form = reactive<TaskForm>({
  title: '', remark: '', metaType: TaskType.http, runLoop: true, cron: toCron(plan), startDate: null, endDate: null,
  assemblyName: '', className: '', method: 'POST', url: '', contentType: JSON_TYPE, headers: [], body: '', bodyParams: [],
  workers: [], params: [], keepers: [], nexts: [], runNow: true,
})
/** The time of a task that runs once, apart from the start of one that repeats */
const once = ref(`${dateText(tomorrow)}T10:00`)
const { errors, show, clear, fail } = useErrors()
const options = shallowRef<TaskOptions>()
const status = ref<number>(TaskStatus.stopped)
/** The name the task has now, whatever is typed */
const saved = ref('')

const { data, message, missing, reload } = useLoad(async () => {
  const [found, task] = await Promise.all([api.taskOptions(), id ? api.task(id) : undefined])
  options.value = found
  if (task) {
    const { view } = task
    status.value = view.status
    saved.value = view.title
    Object.assign(form, {
      title: view.title, remark: task.remark ?? '', metaType: view.metaType, runLoop: view.runLoop, cron: view.cron ?? '',
      startDate: view.runLoop ? view.startDate : null, endDate: view.runLoop ? view.endDate : null,
      assemblyName: task.assemblyName ?? '', className: task.className ?? '', method: task.method ?? 'POST', url: task.url ?? '',
      contentType: task.contentType ?? JSON_TYPE, headers: task.headers, body: task.body ?? '', bodyParams: task.bodyParams,
      workers: view.workers, params: task.params, keepers: task.keepers.map((x) => x.id), nexts: task.nexts.map((x) => x.id), runNow: false,
    })
    if (view.runLoop) Object.assign(plan, toPlan(form.cron))
    else { plan.mode = 'once'; once.value = toInput(view.startDate) }
  } else {
    form.workers = found.workers.filter((x) => x.status === NodeStatus.running).map((x) => x.name)
  }
  unsaved.mark()
  return true
})
const unsaved = useUnsaved(() => [form, form.runLoop ? '' : once.value])

const TYPES = [[TaskType.http, 'HTTP 任务', '按时间请求一个接口地址'], [TaskType.assembly, '程序集任务', '运行你上传的 .NET 程序包']] as const
const MODES: [RunMode, string][] = [['minutes', '每隔几分钟'], ['hourly', '每小时'], ['daily', '每天'], ['weekly', '每周'], ['once', '只运行一次']]
const WEEK = ['周日', '周一', '周二', '周三', '周四', '周五', '周六']

function pick(mode: RunMode) {
  plan.mode = mode
  form.runLoop = mode !== 'once'
  if (form.runLoop) form.cron = toCron(plan)
  clear('cron')
}
/** The choices write the expression, and an expression that was typed finds its choices */
const choose = () => { if (plan.time) { form.cron = toCron(plan); clear('cron') } }
const typed = () => { Object.assign(plan, toPlan(form.cron)); clear('cron') }

// What the server says about the expression
const preview = shallowRef<CronPreview>()
const previewError = ref('')
let timer: ReturnType<typeof setTimeout> | undefined
let turn = 0
watch(() => [form.runLoop, form.cron, form.startDate, form.endDate] as const, ([loop, cron, start, end]) => {
  clearTimeout(timer)
  const mine = ++turn
  if (!loop) return
  timer = setTimeout(async () => {
    try {
      if (!cron.trim()) throw new Error()
      const result = await api.cronPreview(cron, start, end)
      if (mine === turn) { preview.value = result; previewError.value = '' }
    } catch (e) {
      if (mine === turn) { preview.value = undefined; previewError.value = cron.trim() ? messageOf(e) : '请填写 Cron 表达式' }
    }
  }, 250)
}, { immediate: true })

const onceAt = computed(() => parse(fromInput(once.value)))
const times = computed(() => (form.runLoop ? (preview.value?.times ?? []).map((x) => parse(x)!) : onceAt.value === null ? [] : [onceAt.value]))
const words = computed(() => {
  if (!form.runLoop) return onceAt.value === null ? '请选择时间' : `${fullText(onceAt.value)} 运行一次`
  return previewError.value || (preview.value ? (describeCron(form.cron) ?? '自定义规则') : '')
})
const amount = computed(() => {
  if (!form.runLoop) {
    if (onceAt.value === null) return ''
    return onceAt.value > now.value ? distanceText(onceAt.value) : '时间已经过去，启动后会马上运行'
  }
  if (!preview.value) return ''
  const day = parts(parse(preview.value.day)!)
  return `${day.month}月${day.day}日全天运行 ${preview.value.dayCount.toLocaleString('en-US')} 次`
})
const slots = computed(() => (form.runLoop ? (preview.value?.slots ?? []) : times.value.map((x) => Math.floor((x % DAY) / 60000 / SLOT_MINUTES))))
const dayName = (t: number) => { const p = parts(t); return `${p.month}月${p.day}日 ${WEEK[p.weekday]}` }

// The package of an assembly task
const file = ref<HTMLInputElement>()
const pack = shallowRef<PackageInfo | null>()
async function findPackage() {
  const name = form.assemblyName.trim()
  const found = form.metaType === TaskType.assembly && name ? await api.package(name).catch(() => undefined) : undefined
  if (name === form.assemblyName.trim()) pack.value = found
}
let packTimer: ReturnType<typeof setTimeout> | undefined
watch(() => [form.assemblyName, form.metaType], () => { pack.value = undefined; clearTimeout(packTimer); packTimer = setTimeout(findPackage, 300) })
const sizeText = (n: number) => (n < 1024 * 1024 ? `${Math.max(1, Math.round(n / 1024))} KB` : `${(n / 1024 / 1024).toFixed(1)} MB`)

async function upload(e: Event) {
  const input = e.target as HTMLInputElement
  const chosen = input.files?.[0]
  input.value = ''
  if (!chosen) return
  const done = await progress(`正在上传 ${chosen.name}…`, () => api.uploadPackage(chosen), '程序包没有上传成功')
  if (!done) return
  const { name, assembly } = done.value
  if (!form.assemblyName.trim()) form.assemblyName = assembly
  if (form.assemblyName.trim() === assembly) toast('ok', `${name} 已上传`, '任务下次启动时使用新的程序包')
  else toast('warn', `${name} 已上传，但和程序集名称不一致`, `系统会按程序集名称查找 ${form.assemblyName.trim()}.zip`)
  await findPackage()
}

const nextChoice = ref('')
const others = computed(() => (options.value?.tasks ?? []).filter((x) => x.id !== id && !form.nexts.includes(x.id)))
const titleOf = (task: string) => options.value?.tasks.find((x) => x.id === task)?.title ?? '已删除的任务'
function addNext() {
  if (nextChoice.value) form.nexts.push(nextChoice.value)
  nextChoice.value = ''
}

const saving = ref(false)
function check() {
  const found: Record<string, string> = {}
  const need = (field: keyof TaskForm, text: string) => { if (!String(form[field] ?? '').trim()) found[field] = text }
  need('title', '请填写任务名称')
  if (form.runLoop) need('cron', '请填写 Cron 表达式')
  else if (onceAt.value === null) found.startDate = '请选择运行时间'
  if (form.metaType === TaskType.http) need('url', '请填写请求地址')
  else { need('assemblyName', '请填写程序集名称'); need('className', '请填写执行类名称') }
  if (!form.workers.length) found.workers = '请至少选择一个执行节点'
  return found
}

async function save() {
  if (saving.value || show(check())) return
  saving.value = true
  const body: TaskForm = { ...form, startDate: form.runLoop ? form.startDate : fromInput(once.value), endDate: form.runLoop ? form.endDate : null }
  const loading = toast('load', form.runNow && !id ? '正在保存并启动…' : '正在保存…')
  try {
    let target = id
    if (id) {
      await api.editTask(id, body)
      toast('ok', `任务“${form.title.trim()}”已保存`, '启动后按新的设置运行')
    } else {
      const result = await api.createTask(body)
      target = result.id
      if (result.started === false) toast('err', `任务“${form.title.trim()}”已保存，但没有启动成功`, result.reason ?? undefined)
      else toast('ok', `任务“${form.title.trim()}”已保存`, result.started ? waitingText(result.waiting) ?? '已经启动，会按设定的时间运行' : '还没有启动，需要时在列表里启动')
    }
    unsaved.mark()
    await router.push(`/tasks/${target}`)
  } catch (e) {
    fail(e, '任务没有保存成功')
  } finally {
    saving.value = false
    drop(loading)
  }
}
</script>

<template>
  <NotFoundPage v-if="missing" />
  <template v-else>
    <TrailBar :up="id ? [['任务列表', '/tasks'], [saved || '任务详情', `/tasks/${id}`]] : [['任务列表', '/tasks']]" :at="id ? '编辑任务' : '创建任务'" />
    <div class="head">
      <h1>{{ id ? '编辑任务' : '创建任务' }}</h1>
      <div class="row">
        <BackLink :to="id ? `/tasks/${id}` : '/tasks'" />
        <button v-if="data && status === TaskStatus.stopped" type="submit" form="task" class="btn primary" :aria-disabled="saving"><KindIcon v-if="saving" kind="load" :size="16" />保存任务</button>
      </div>
    </div>

    <section v-if="!data" class="card"><LoadState :message="message" @retry="reload()" /></section>
    <section v-else-if="status !== TaskStatus.stopped" class="card">
      <EmptyState title="任务正在运行，不能编辑" text="先停止任务，再修改设置。"><RouterLink class="btn primary" :to="`/tasks/${id}`">查看任务</RouterLink></EmptyState>
    </section>
    <div v-else class="split">
      <form id="task" class="form" novalidate @submit.prevent="save">
        <fieldset class="card">
          <legend>基本信息</legend>
          <div class="stack">
            <div class="types" role="group" aria-label="任务类型">
              <button v-for="[type, text, about] in TYPES" :key="type" type="button" :aria-pressed="form.metaType === type" @click="form.metaType = type"><strong>{{ text }}</strong><span class="small">{{ about }}</span></button>
            </div>
            <div class="grid-2">
              <FormField v-slot="f" label="任务名称" :error="errors.title"><input v-bind="f" v-model="form.title" class="input" type="text" maxlength="100" @input="clear('title')" /></FormField>
              <FormField v-slot="f" label="备注" :error="errors.remark"><input v-bind="f" v-model="form.remark" class="input" type="text" maxlength="500" /></FormField>
            </div>
          </div>
        </fieldset>

        <fieldset class="card">
          <legend>运行时间</legend>
          <div class="stack">
            <div class="pills" role="group" aria-label="运行频率">
              <button v-for="[mode, text] in MODES" :key="mode" type="button" class="pill" :aria-pressed="plan.mode === mode" @click="pick(mode)">{{ text }}</button>
            </div>
            <p class="sentence">
              <template v-if="plan.mode === 'minutes'">每隔 <select v-model.number="plan.every" aria-label="间隔分钟数" @change="choose"><option v-for="x in MINUTE_STEPS" :key="x">{{ x }}</option></select> 分钟运行一次</template>
              <template v-else-if="plan.mode === 'hourly'">每小时的第 <select v-model.number="plan.minute" aria-label="第几分钟" @change="choose"><option v-for="x in 60" :key="x">{{ x - 1 }}</option></select> 分钟运行</template>
              <template v-else-if="plan.mode === 'daily'">每天 <input v-model="plan.time" type="time" aria-label="运行时间" @input="choose" /> 运行</template>
              <template v-else-if="plan.mode === 'weekly'">每 <select v-model.number="plan.weekday" aria-label="星期几" @change="choose"><option v-for="x in [1, 2, 3, 4, 5, 6, 0]" :key="x" :value="x">{{ WEEK[x] }}</option></select> <input v-model="plan.time" type="time" aria-label="运行时间" @input="choose" /> 运行</template>
              <template v-else-if="plan.mode === 'once'">在 <input v-model="once" type="datetime-local" step="1" aria-label="运行时间" :aria-invalid="errors.startDate ? 'true' : undefined" @input="clear('startDate')" /> 运行一次</template>
              <template v-else>按下面的 Cron 表达式运行</template>
            </p>
            <span v-if="!form.runLoop && errors.startDate" class="error" role="alert">{{ errors.startDate }}</span>
            <template v-if="form.runLoop">
              <FormField v-slot="f" label="Cron 表达式" :error="errors.cron" tip="六段依次是：秒 分 时 日 月 周，最后可以加年。例如 0 30 1 * * ? 表示每天 01:30" hint="由上面的选择自动生成，也可以直接改写。依次为：秒 分 时 日 月 周 [年]">
                <input v-bind="f" v-model="form.cron" class="input cron" type="text" maxlength="50" spellcheck="false" autocomplete="off" @input="typed" />
              </FormField>
              <div class="grid-2">
                <FormField v-slot="f" label="开始时间" :error="errors.startDate" hint="留空表示启动后就开始"><input v-bind="f" class="input" type="datetime-local" step="1" :value="toInput(form.startDate)" @input="form.startDate = fromInput(($event.target as HTMLInputElement).value); clear('endDate')" /></FormField>
                <FormField v-slot="f" label="停止时间" :error="errors.endDate" hint="留空表示不限制停止时间"><input v-bind="f" class="input" type="datetime-local" step="1" :value="toInput(form.endDate)" @input="form.endDate = fromInput(($event.target as HTMLInputElement).value); clear('endDate')" /></FormField>
              </div>
            </template>
          </div>
        </fieldset>

        <fieldset class="card">
          <legend>{{ form.metaType === TaskType.http ? '请求设置' : '程序设置' }}</legend>
          <div class="stack">
            <template v-if="form.metaType === TaskType.assembly">
              <div class="grid-2">
                <FormField v-slot="f" label="程序集名称" :error="errors.assemblyName" hint="不带 .dll，和程序包的文件名一致"><input v-bind="f" v-model="form.assemblyName" class="input" type="text" maxlength="200" spellcheck="false" @input="clear('assemblyName')" /></FormField>
                <FormField v-slot="f" label="执行类名称" :error="errors.className" hint="包含命名空间的完整类名"><input v-bind="f" v-model="form.className" class="input" type="text" maxlength="200" spellcheck="false" @input="clear('className')" /></FormField>
              </div>
              <div class="package">
                <span v-if="pack"><strong class="block">{{ pack.name }}</strong><span class="small">{{ sizeText(pack.size) }}，{{ pack.time }} 上传，可以使用</span></span>
                <span v-else-if="pack === null"><strong class="block">没有找到 {{ form.assemblyName.trim() }}.zip</strong><span class="small">上传以后任务才能启动</span></span>
                <span v-else><strong class="block">上传程序包</strong><span class="small">把编译结果打成 .zip，文件名和程序集名称一致</span></span>
                <button type="button" class="btn" @click="file?.click()">{{ pack ? '更换程序包' : '选择程序包' }}</button>
                <input ref="file" type="file" accept=".zip" hidden aria-label="程序包文件" @change="upload" />
              </div>
            </template>
            <template v-else>
              <div class="request">
                <FormField v-slot="f" label="请求方式" :error="errors.method"><select v-bind="f" v-model="form.method" class="input"><option v-for="x in ['POST', 'GET', 'PUT', 'DELETE']" :key="x">{{ x }}</option></select></FormField>
                <FormField v-slot="f" label="请求地址" :error="errors.url"><input v-bind="f" v-model="form.url" class="input" type="url" maxlength="500" placeholder="http://" spellcheck="false" @input="clear('url')" /></FormField>
              </div>
              <FormField v-slot="f" label="数据格式" :error="errors.contentType"><select v-bind="f" v-model="form.contentType" class="input"><option>{{ JSON_TYPE }}</option><option>{{ FORM_TYPE }}</option></select></FormField>
              <ParamRows v-model="form.headers" label="自定义请求头" add="添加请求头" remark />
              <ParamRows v-if="form.contentType === FORM_TYPE" v-model="form.bodyParams" label="数据内容" add="添加数据" remark />
              <FormField v-else v-slot="f" label="数据内容" :error="errors.body"><textarea v-bind="f" v-model="form.body" class="input mono" rows="4" spellcheck="false" placeholder="{ }" /></FormField>
            </template>
            <FormField label="执行节点" group :error="errors.workers"><WorkerChecks v-model="form.workers" :workers="options!.workers" @change="clear('workers')" /></FormField>
          </div>
        </fieldset>

        <fieldset class="card">
          <legend>参数、告警与后置任务</legend>
          <div class="stack">
            <ParamRows v-model="form.params" label="自定义参数" add="添加参数" remark />
            <FormField label="监护人" group hint="运行异常时发邮件给监护人">
              <div class="pills"><label v-for="u in options!.users" :key="u.id" class="check"><input v-model="form.keepers" type="checkbox" :value="u.id" /><span>{{ u.realName || u.userName }}<span v-if="!u.hasEmail" class="small">（没有邮箱）</span></span></label></div>
            </FormField>
            <FormField v-slot="f" label="后置任务" hint="这个任务运行成功后，接着触发它们">
              <div v-if="form.nexts.length" class="pills">
                <span v-for="x in form.nexts" :key="x" class="chosen">{{ titleOf(x) }}<button type="button" class="link" :aria-label="`移除后置任务${titleOf(x)}`" @click="form.nexts = form.nexts.filter((n) => n !== x)">移除</button></span>
              </div>
              <select v-bind="f" v-model="nextChoice" class="input" @change="addNext"><option value="">{{ form.nexts.length ? '再添加一个任务' : '不触发其他任务' }}</option><option v-for="x in others" :key="x.id" :value="x.id">{{ x.title }}</option></select>
            </FormField>
            <div v-if="!id"><label class="check"><input v-model="form.runNow" type="checkbox" />创建成功后立即启动</label></div>
          </div>
        </fieldset>
      </form>

      <aside class="card preview" aria-label="运行预览">
        <div><h2>运行预览</h2><div class="result"><p :class="{ wrong: form.runLoop && previewError }" aria-live="polite">{{ words }}</p><p v-if="amount">{{ amount }}</p></div></div>
        <div>
          <svg viewBox="0 0 1440 48" preserveAspectRatio="none" role="img" aria-label="一天内的运行时刻"><path :d="slots.map((x) => `M${x * SLOT_MINUTES + 2} 10V38`).join('')" stroke="currentColor" stroke-width="2" vector-effect="non-scaling-stroke" /></svg>
          <div class="scale"><span v-for="h in ['00:00', '06:00', '12:00', '18:00', '24:00']" :key="h">{{ h }}</span></div>
        </div>
        <div v-if="times.length">
          <strong>接下来的运行时间</strong>
          <ol><li v-for="t in times" :key="t"><span class="muted">{{ dayName(t) }}</span><span class="num">{{ clockText(t, true) }}</span></li></ol>
        </div>
      </aside>
    </div>
  </template>
</template>

<style scoped>
.form { flex: 999 1 560px; min-width: 0; display: flex; flex-direction: column; gap: 20px; }
fieldset { border: 0; margin: 0; }
legend { float: left; width: 100%; padding: 0; margin: 0 0 14px; font-size: 16px; font-weight: 700; }
legend + * { clear: both; }
.types { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(240px, 100%), 1fr)); gap: 12px; }
.types button { text-align: left; border: 2px solid var(--line); border-radius: 7px; padding: 10px 14px; background: #fff; }
.types button[aria-pressed='true'] { border-color: var(--navy); background: #f1f5fb; }
.types strong { display: block; }
.sentence { background: var(--page); border-radius: 8px; padding: 12px 16px; font-size: 18px; line-height: 1.9; font-weight: 700; }
.sentence select, .sentence input { height: 40px; border: 0; border-bottom: 3px solid var(--yellow); border-radius: 6px 6px 0 0; background: #fff; padding: 0 12px; font-weight: 700; max-width: 100%; }
.sentence [aria-invalid] { border-color: var(--danger); }
.input.cron { font-size: 16px; }
.package { border: 1px dashed var(--field); border-radius: 7px; padding: 12px 16px; display: flex; flex-wrap: wrap; gap: 12px; align-items: center; justify-content: space-between; overflow-wrap: anywhere; }
.request { display: grid; grid-template-columns: 110px minmax(0, 1fr); gap: 12px; }
.chosen { display: inline-flex; align-items: center; min-height: var(--button); padding: 0 6px 0 12px; border: 1px solid var(--navy); border-radius: 7px; font-weight: 700; }
.preview { flex: 1 1 380px; display: flex; flex-direction: column; gap: 14px; position: sticky; top: 16px; }
.result .wrong { font-size: 15px; color: var(--danger); }
svg { display: block; width: 100%; height: 40px; border-radius: 6px; background: var(--page); }
.scale { display: flex; justify-content: space-between; font-family: var(--num); font-size: 13px; color: var(--muted); padding-top: 6px; }
ol { list-style: none; margin: 8px 0 0; padding: 0; }
li { display: flex; justify-content: space-between; align-items: baseline; padding: 7px 0; border-top: 1px solid var(--line); }
li .num { font-size: 16px; line-height: 1.2; }
@media (max-width: 900px) { .preview { position: static; } }
@media (max-width: 600px) { .sentence select, .sentence input { height: 44px; } }
</style>
