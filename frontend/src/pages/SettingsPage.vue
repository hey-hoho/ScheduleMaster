<script setup lang="ts">
import { computed, reactive, ref, shallowRef } from 'vue'
import { api } from '../lib/api'
import { drop, messageOf, toast } from '../lib/feedback'
import { session } from '../lib/session'
import { useErrors, useLoad, useUnsaved } from '../lib/use'
import InlineAlert from '../ui/InlineAlert.vue'
import KindIcon from '../ui/KindIcon.vue'
import LoadState from '../ui/LoadState.vue'

interface Item { key: string; name: string; about: string; unit?: string; choices?: [string, string][]; type?: string; wide?: boolean }
const PASSWORD = 'Email_FromAccountPwd'
const form = reactive<Record<string, string>>({})
const original = shallowRef<Record<string, string>>({})
const to = ref(session.value?.email ?? '')

const { errors, show, clear, fail } = useErrors()
const unsaved = useUnsaved(() => form)
const { data, message, reload } = useLoad(async () => {
  const found = await api.settings()
  original.value = { ...found.values, [PASSWORD]: '' }
  undo()
  return found
})
function undo() {
  Object.assign(form, original.value)
  show({})
  unsaved.mark()
}

const waits = computed(() => {
  const [n, s] = [Number(form.DelayTask_RetryTimes), Number(form.DelayTask_RetrySpans)]
  return n > 0 && s > 0 ? `，现在是 ${Array.from({ length: Math.min(n, 5) }, (_, i) => (i + 1) * s).join('、')}${n > 5 ? '…' : ''} 秒` : ''
})
const GROUPS = computed<{ id: string; title: string; items: Item[] }[]>(() => [
  { id: 'system', title: '系统', items: [
    { key: 'System_WorkerUnHealthTimes', name: '节点允许无响应次数', about: '健康检查连续失败达到这个次数，节点会被下线。默认 3', unit: '次' },
    { key: 'System_LogRetentionDays', name: '系统日志保留天数', about: '过期日志每小时自动清理一次。填 0 表示不清理', unit: '天' },
    { key: 'System_TraceRetentionDays', name: '运行记录保留天数', about: '填 0 表示不清理。首页的统计数字不受影响', unit: '天' },
  ] },
  { id: 'http', title: 'HTTP 任务', items: [{ key: 'Http_RequestTimeout', name: '请求超时时间', about: '超过这个时间没有响应，按失败处理。默认 10 秒', unit: '秒' }] },
  { id: 'assembly', title: '程序集任务', items: [{ key: 'Assembly_ImagePullPolicy', name: '程序包拉取策略', about: '任务启动时，节点从哪里取程序包', choices: [['Always', '总是重新拉取'], ['IfNotPresent', '本地没有时才拉取']] }] },
  { id: 'delayed', title: '延时任务', items: [
    { key: 'DelayTask_DelayPattern', name: '延迟模式', about: '按哪个时间决定何时执行', choices: [['Relative', '相对时间'], ['Absolute', '绝对时间']] },
    { key: 'DelayTask_RetryTimes', name: '回调失败重试次数', about: '默认 3 次', unit: '次' },
    { key: 'DelayTask_RetrySpans', name: '回调失败重试间隔', about: `间隔会逐次递增${waits.value}`, unit: '秒' },
  ] },
  { id: 'email', title: '告警邮件', items: [
    { key: 'Email_SmtpServer', name: '邮件服务器', about: 'SMTP 地址', wide: true },
    { key: 'Email_SmtpPort', name: '端口', about: 'SMTP 端口号', unit: '' },
    { key: 'Email_FromAccount', name: '发件人账号', about: '告警邮件从这个邮箱发出', type: 'email', wide: true },
    { key: PASSWORD, name: '发件人密码', about: '邮箱的登录密码或授权码', type: 'password', wide: true },
  ] },
])

const saving = ref(false)
async function save() {
  if (saving.value) return
  saving.value = true
  try {
    const changed = Object.fromEntries(Object.entries(form).map(([k, v]) => [k, String(v)] as const).filter(([k, v]) => v !== original.value[k]))
    await api.saveSettings(changed)
    toast('ok', '设置已保存', '工作节点最多 10 分钟后生效')
    await reload(true)
  } catch (e) {
    fail(e, '设置没有保存成功')
  } finally { saving.value = false }
}

const test = ref<{ ok: boolean; text: string }>()
const testing = ref(false)
async function sendTest() {
  if (testing.value) return
  testing.value = true
  test.value = undefined
  const loading = toast('load', '正在发送测试邮件…')
  try {
    const sent = await api.testEmail({ server: form.Email_SmtpServer, port: String(form.Email_SmtpPort), account: form.Email_FromAccount, password: form[PASSWORD], to: to.value })
    test.value = { ok: true, text: `已发到 ${sent.to}，请到收件箱里查看。` }
  } catch (e) {
    test.value = { ok: false, text: messageOf(e) }
  } finally {
    drop(loading)
    testing.value = false
  }
}
</script>

<template>
  <div class="head"><div><h1>系统设置</h1><p class="lead">不需要重启，工作节点最多 10 分钟后生效</p></div><button v-if="data" type="submit" form="settings" class="btn primary" :disabled="!unsaved.dirty.value">保存设置</button></div>
  <section v-if="!data" class="card"><LoadState :message="message" title="设置加载失败" @retry="reload()" /></section>
  <div v-else class="split">
    <nav class="groups" aria-label="设置分组"><RouterLink v-for="g in GROUPS" :key="g.id" :to="`#${g.id}`" active-class="" exact-active-class="">{{ g.title }}</RouterLink></nav>
    <form id="settings" class="form" novalidate autocomplete="off" @submit.prevent="save">
      <section v-for="g in GROUPS" :id="g.id" :key="g.id" class="card" :aria-labelledby="`${g.id}-title`">
        <h2 :id="`${g.id}-title`">{{ g.title }}</h2>
        <div v-for="x in g.items" :key="x.key" class="setting">
          <div><label :id="`${x.key}-n`" :for="x.choices ? undefined : x.key">{{ x.name }}</label><span class="small">{{ x.about }}</span></div>
          <div class="value">
            <div v-if="x.choices" class="pills" role="radiogroup" :aria-labelledby="`${x.key}-n`"><label v-for="[value, text] in x.choices" :key="value" class="check"><input v-model="form[x.key]" type="radio" :name="x.key" :value="value" />{{ text }}</label></div>
            <div v-else class="line"><input :id="x.key" v-model="form[x.key]" class="input" :class="{ short: !x.wide }" :type="x.type ?? 'text'" :inputmode="x.unit !== undefined ? 'numeric' : undefined" :autocomplete="x.type === 'password' ? 'new-password' : 'off'" :placeholder="x.key === PASSWORD && data.hasPassword ? '已设置，留空则不修改' : undefined" :aria-invalid="errors[x.key] ? 'true' : undefined" :aria-describedby="`${x.key}-e`" @input="clear(x.key)" /><span>{{ x.unit }}</span></div>
            <span :id="`${x.key}-e`" class="error" role="alert">{{ errors[x.key] }}</span>
          </div>
        </div>
        <template v-if="g.id === 'email'">
          <div class="setting">
            <div><label for="test-to">测试发送</label><span class="small">用上面填写的配置发一封测试邮件，不必先保存</span></div>
            <div class="value"><div class="line"><input id="test-to" v-model="to" class="input" type="email" placeholder="收件人邮箱" @keydown.enter.prevent="sendTest" /><button type="button" class="btn" :aria-disabled="testing" @click="sendTest"><KindIcon v-if="testing" kind="load" :size="16" />发送测试邮件</button></div></div>
          </div>
          <InlineAlert v-if="test" :kind="test.ok ? 'ok' : 'err'" :title="test.ok ? '测试邮件已发送' : '测试邮件没有发送成功'" :text="test.text" closable @close="test = undefined" />
        </template>
      </section>
      <div v-if="unsaved.dirty.value" class="bar"><strong>有修改还没有保存</strong><div class="row"><button type="button" class="btn" @click="undo">放弃修改</button><button type="submit" class="btn cta" :aria-disabled="saving">保存设置</button></div></div>
    </form>
  </div>
</template>

<style scoped>
.groups { flex: 0 0 180px; position: sticky; top: 16px; display: flex; flex-direction: column; gap: 4px; }
.groups a { padding: 10px 14px; border-radius: 7px; color: var(--navy); text-decoration: none; font-weight: 500; }
.groups a:hover { background: #fff; }
.form { flex: 1 1 540px; min-width: 0; display: flex; flex-direction: column; gap: 24px; }
.setting { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1.2fr); gap: 8px 24px; align-items: center; padding: 16px 0; border-top: 1px solid var(--line); }
h2 + .setting { border-top: 0; }
.setting label:not(.check) { display: block; font-weight: 700; }
.value { min-width: 0; }
.line { display: flex; flex-wrap: wrap; gap: 10px; align-items: center; }
.line .input { flex: 1 1 200px; max-width: 360px; }
.line .input.short { flex: 0 0 110px; font-family: var(--num); font-weight: 600; }
.error:empty { display: none; }
.bar { position: sticky; bottom: 16px; z-index: 5; background: var(--navy); color: #fff; border-radius: 10px; padding: 14px 20px; display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 12px; box-shadow: 0 8px 24px rgba(20, 34, 79, 0.3); }
@media (max-width: 900px) {
  .groups { flex: 1 1 100%; position: static; flex-direction: row; flex-wrap: wrap; }
  .form { flex-basis: 100%; }
}
@media (max-width: 600px) { .setting { grid-template-columns: minmax(0, 1fr); } }
</style>
