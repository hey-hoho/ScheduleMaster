<script setup lang="ts">
import { reactive } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, type NodeForm } from '../lib/api'
import { toast } from '../lib/feedback'
import { useErrors, useLoad, useUnsaved } from '../lib/use'
import FormField from '../ui/FormField.vue'
import LoadState from '../ui/LoadState.vue'
import NotFoundPage from './NotFoundPage.vue'

const route = useRoute()
const router = useRouter()
const name = route.path === '/nodes/edit' ? String(route.query.name ?? '') : undefined
const form = reactive<NodeForm>({ name: '', machine: '', protocol: 'http', host: '', priority: 1, maxConcurrency: 20 })
const { errors, show, clear, fail } = useErrors()
const unsaved = useUnsaved(() => form)
const { data, message, missing, reload } = useLoad(async () => {
  const node = name === undefined ? undefined : await api.node(name)
  if (node) Object.assign(form, { name: node.name, machine: node.machine ?? '', protocol: node.protocol, host: node.host, priority: node.priority, maxConcurrency: node.maxConcurrency })
  unsaved.mark()
  return { master: node?.type === 'master' }
})
const whole = (x: number | '', max: number) => x !== '' && Number.isInteger(x) && x >= 0 && x <= max

let saving = false
async function save() {
  if (saving) return
  const found: Record<string, string> = {}
  if (!form.name.trim()) found.name = '请填写节点名称'
  if (!form.host.trim()) found.host = '请填写主机地址'
  if (!whole(form.priority, 1000)) found.priority = '请填写 0 到 1000 之间的整数'
  if (!whole(form.maxConcurrency, 200)) found.maxConcurrency = '请填写 0 到 200 之间的整数'
  if (show(found)) return
  saving = true
  try {
    await (name === undefined ? api.addNode(form) : api.editNode(form))
    unsaved.mark()
    toast('ok', `节点 ${form.name.trim()} 已保存`, name === undefined ? '启动 worker 程序后，在列表里点“连接”' : undefined)
    await router.push('/nodes')
  } catch (e) {
    fail(e, '节点没有保存成功')
  } finally { saving = false }
}
</script>

<template>
  <NotFoundPage v-if="missing" />
  <template v-else>
    <div class="head"><div><RouterLink to="/nodes">节点管理</RouterLink><h1>{{ name === undefined ? '添加节点' : '编辑节点' }}</h1></div><div class="row"><RouterLink class="btn" to="/nodes">返回</RouterLink><button v-if="data" type="submit" form="node" class="btn primary">保存节点</button></div></div>
    <section v-if="!data" class="card"><LoadState :message="message" @retry="reload()" /></section>
    <div v-else class="split">
      <form id="node" class="card wide" novalidate @submit.prevent="save">
        <div class="grid-2">
          <FormField v-slot="f" label="节点名称" :hint="name === undefined ? '添加后不能修改，要和 worker 配置里的名称一致' : '添加后不能修改'" :error="errors.name"><input v-bind="f" v-model="form.name" class="input" type="text" maxlength="50" :readonly="name !== undefined" @input="clear('name')" /></FormField>
          <FormField v-slot="f" label="主机名" :error="errors.machine"><input v-bind="f" v-model="form.machine" class="input" type="text" maxlength="100" /></FormField>
          <FormField v-slot="f" label="访问协议" :error="errors.protocol"><select v-bind="f" v-model="form.protocol" class="input"><option>http</option><option>https</option></select></FormField>
          <FormField v-slot="f" label="主机地址" hint="格式为 IP:端口" :error="errors.host"><input v-bind="f" v-model="form.host" class="input" type="text" maxlength="100" spellcheck="false" @input="clear('host')" /></FormField>
          <template v-if="!data.master">
            <FormField v-slot="f" label="权重" tip="有多个可用节点时，系统按权重随机挑选。数字越大，被选中的机会越多；填 0 表示尽量不选。" hint="0 到 1000" :error="errors.priority"><input v-bind="f" v-model.number="form.priority" class="input" type="number" min="0" max="1000" @input="clear('priority')" /></FormField>
            <FormField v-slot="f" label="任务并发量" tip="这个节点能同时执行任务的最大数量。" hint="0 到 200" :error="errors.maxConcurrency"><input v-bind="f" v-model.number="form.maxConcurrency" class="input" type="number" min="0" max="200" @input="clear('maxConcurrency')" /></FormField>
          </template>
        </div>
      </form>
      <section class="card sea side">
        <div class="text">
          <h2>{{ name === undefined ? `${form.name.trim() || '新节点'}保存后先处于下线状态，需要手动连接` : '修改什么时候生效？' }}</h2>
          <template v-if="name === undefined"><strong>接下来</strong><ol><li>在这台机器上启动 worker 程序</li><li>回到节点管理，点“连接”</li><li>点“启用”，开始接收任务</li></ol></template>
          <p v-else>权重保存后马上生效，其他设置在重新连接节点后生效。自动注册的节点重新启用或重启后，会换回它自己配置里的值。</p>
        </div>
        <div class="sand" />
      </section>
    </div>
  </template>
</template>

<style scoped>
.split > .card.side { gap: 0; }
.text { padding: 24px; }
.text strong { display: block; margin-top: 16px; }
ol { margin: 6px 0 0; padding-left: 20px; line-height: 2; }
p { margin-top: 8px; }
.sand { height: 48px; background: var(--sand); }
</style>
