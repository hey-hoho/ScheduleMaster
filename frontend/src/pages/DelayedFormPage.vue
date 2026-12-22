<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import { api, NodeStatus, type DelayedForm } from '../lib/api'
import { waits } from '../lib/delayed'
import { drop, toast } from '../lib/feedback'
import { clockText, durationText, fromInput, fullText, MINUTE, now, parse, SECOND, toInput } from '../lib/time'
import { useErrors, useLoad, useUnsaved } from '../lib/use'
import FormField from '../ui/FormField.vue'
import KindIcon from '../ui/KindIcon.vue'
import LoadState from '../ui/LoadState.vue'
import ParamRows from '../ui/ParamRows.vue'
import WorkerChecks from '../ui/WorkerChecks.vue'

const FORM_TYPE = 'application/x-www-form-urlencoded'
const JSON_TYPE = 'application/json'
const PRESETS = [600, 1800, 7200, 86400, 604800]
const MAX_DELAY = 99999999
const router = useRouter()
const form = reactive<DelayedForm>({ sourceApp: '', topic: '', contentKey: '', delaySeconds: 1800, delayTime: null, notifyUrl: '', contentType: JSON_TYPE, body: '', bodyParams: [], workers: [] })
const { errors, show, clear, fail } = useErrors()
const unsaved = useUnsaved(() => form)
const { data, message, reload } = useLoad(async () => {
  const found = await api.delayedOptions()
  form.workers = found.workers.filter((x) => x.status === NodeStatus.running).map((x) => x.name)
  unsaved.mark()
  return found
})

/**
 * The two times describe the same moment. The one that was filled in stays as it is,
 * and the other follows, also while the clock moves on.
 */
const fixed = ref<number | null>(null)
const at = computed(() => fixed.value ?? now.value + (Number(form.delaySeconds) || 0) * SECOND)
const wait = computed(() => (fixed.value === null ? Number(form.delaySeconds) || 0 : Math.round((fixed.value - now.value) / SECOND)))
function pick(seconds: number) { fixed.value = null; form.delaySeconds = seconds; clear('delaySeconds'); clear('delayTime') }
function setTime(text: string) {
  const time = parse(fromInput(text))
  if (time !== null) { fixed.value = time; form.delaySeconds = Math.round((time - now.value) / SECOND); clear('delaySeconds'); clear('delayTime') }
}
const waitText = computed(() => {
  if (wait.value <= 0) return '0 秒'
  // While the clock runs down, whole minutes are easier to read
  return durationText(fixed.value !== null && wait.value > 120 ? Math.round(wait.value / 60) * 60 : wait.value)
})

const saving = ref(false)
async function save() {
  if (saving.value) return
  const found: Record<string, string> = {}
  for (const [field, text] of [['sourceApp', '请填写来源'], ['topic', '请填写主题'], ['contentKey', '请填写业务关键字'], ['notifyUrl', '请填写回调地址']] as const) if (!form[field].trim()) found[field] = text
  if (wait.value < 1 || wait.value > MAX_DELAY) found[fixed.value === null ? 'delaySeconds' : 'delayTime'] = fixed.value === null ? `请填写 1 到 ${MAX_DELAY} 之间的秒数` : '要晚于现在的时间'
  if (!form.workers.length) found.workers = '请至少选择一个执行节点'
  if (show(found)) return
  saving.value = true
  const loading = toast('load', '正在保存…')
  try {
    const result = await api.createDelayed({ ...form, delaySeconds: wait.value, delayTime: fullText(at.value) })
    unsaved.mark()
    if (result.started) toast('ok', '延时任务已创建', `${form.contentKey.trim()}，等待执行`)
    else toast('err', '延时任务已保存，但没有交给节点', `${result.reason ?? ''}。可以稍后点“重置”再试`)
    await router.push(`/delayed/${result.id}`)
  } catch (e) {
    fail(e, '延时任务没有保存成功')
  } finally {
    saving.value = false
    drop(loading)
  }
}
</script>

<template>
  <div class="head">
    <div><RouterLink to="/delayed">延时任务</RouterLink><h1>创建延时任务</h1></div>
    <div class="row"><RouterLink class="btn" to="/delayed">返回</RouterLink><button v-if="data" type="submit" form="delayed" class="btn primary" :aria-disabled="saving"><KindIcon v-if="saving" kind="load" :size="16" />保存任务</button></div>
  </div>
  <section v-if="!data" class="card"><LoadState :message="message" @retry="reload()" /></section>
  <div v-else class="split">
    <form id="delayed" class="wide" novalidate @submit.prevent="save">
      <section class="card stack">
        <h2>这是什么任务</h2>
        <div class="grid-2">
          <FormField v-slot="f" label="来源" hint="由哪个应用创建" :error="errors.sourceApp"><input v-bind="f" v-model="form.sourceApp" class="input" type="text" maxlength="50" @input="clear('sourceApp')" /></FormField>
          <FormField v-slot="f" label="主题" hint="任务的业务类型" :error="errors.topic"><input v-bind="f" v-model="form.topic" class="input" type="text" maxlength="100" @input="clear('topic')" /></FormField>
          <FormField v-slot="f" label="业务关键字" hint="业务数据的唯一编码，例如订单号" :error="errors.contentKey"><input v-bind="f" v-model="form.contentKey" class="input" type="text" maxlength="100" @input="clear('contentKey')" /></FormField>
        </div>
      </section>
      <section class="card stack">
        <h2>什么时候执行</h2>
        <div class="pills" role="group" aria-label="延迟时间"><button v-for="x in PRESETS" :key="x" type="button" class="pill" :aria-pressed="fixed === null && form.delaySeconds === x" @click="pick(x)">{{ durationText(x) }}</button></div>
        <p class="sentence">创建后等待 <span>{{ waitText }}</span> 执行</p>
        <div class="grid-2">
          <FormField v-slot="f" label="延迟相对时间（秒）" :error="errors.delaySeconds"><input v-bind="f" class="input" type="number" min="1" :max="MAX_DELAY" :value="fixed === null ? form.delaySeconds : wait" @input="pick(Math.floor(Number(($event.target as HTMLInputElement).value)))" /></FormField>
          <FormField v-slot="f" label="延迟绝对时间" :error="errors.delayTime"><input v-bind="f" class="input" type="datetime-local" step="1" :value="toInput(fullText(at))" @change="setTime(($event.target as HTMLInputElement).value)" /></FormField>
        </div>
        <span class="small">两个时间会一起换算。系统当前按{{ data.settings.absolute ? '绝对' : '相对' }}时间执行，可在<RouterLink to="/settings#delayed">系统设置</RouterLink>里切换。</span>
      </section>
      <section class="card stack">
        <h2>到时候通知谁</h2>
        <FormField v-slot="f" label="回调地址" hint="只支持 POST" :error="errors.notifyUrl"><input v-bind="f" v-model="form.notifyUrl" class="input" type="url" maxlength="255" placeholder="http://" spellcheck="false" @input="clear('notifyUrl')" /></FormField>
        <div class="pills" role="group" aria-label="数据格式"><label v-for="x in [JSON_TYPE, FORM_TYPE]" :key="x" class="check"><input v-model="form.contentType" type="radio" name="format" :value="x" @change="clear('body')" />{{ x }}</label></div>
        <FormField v-if="form.contentType === JSON_TYPE" v-slot="f" label="回调参数" :error="errors.body"><textarea v-bind="f" v-model="form.body" class="input mono" rows="3" maxlength="1000" spellcheck="false" placeholder="{ }" @input="clear('body')" /></FormField>
        <template v-else><ParamRows v-model="form.bodyParams" label="回调参数" add="添加参数" /><span v-if="errors.body" class="error" role="alert">{{ errors.body }}</span></template>
        <FormField label="执行节点" group :error="errors.workers"><WorkerChecks v-model="form.workers" :workers="data.workers" @change="clear('workers')" /></FormField>
      </section>
    </form>
    <div class="side">
      <section class="card dark">
        <h2>执行预览</h2>
        <p class="when">{{ fullText(at) }}</p>
        <p class="faint">假设现在 {{ clockText(Math.floor(now / MINUTE) * MINUTE) }} 创建</p>
        <ol>
          <li><strong>到时间后</strong><span>向回调地址发送 POST 请求</span></li>
          <li><strong>算作成功</strong><span>响应状态码是 2xx，并且内容包含 success</span></li>
          <li><strong>算作失败</strong><span>分别等 {{ waits(data.settings) }} 秒后重试，共 {{ data.settings.retryTimes }} 次</span></li>
          <li><strong>全部失败</strong><span>状态变为异常，并发邮件给创建人</span></li>
        </ol>
      </section>
      <section class="card"><h2>接口要能重复处理</h2><p class="note">重试和重置会让同一个任务多次回调。请确保业务接口收到重复请求时，结果不变。</p></section>
    </div>
  </div>
</template>

<style scoped>
.sentence { background: var(--page); border-radius: 8px; padding: 18px 22px; font-size: 24px; line-height: 1.6; font-weight: 700; }
.sentence span { border-bottom: 4px solid var(--yellow); }
.when { margin-top: 8px; font-size: 26px; line-height: 1.35; font-weight: 700; color: var(--yellow); }
.faint { margin: 4px 0 16px; color: var(--navy-muted); }
ol { list-style: none; margin: 0; padding: 0; }
li { padding: 12px 0; border-top: 1px solid var(--navy-line); }
li strong { display: block; }
li span { color: var(--navy-muted); }
</style>
