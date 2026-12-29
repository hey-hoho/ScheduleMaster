<script setup lang="ts">
import { reactive } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../lib/api'
import { toast } from '../lib/feedback'
import { useErrors, useLoad, useUnsaved } from '../lib/use'
import BackLink from '../ui/BackLink.vue'
import FormField from '../ui/FormField.vue'
import LoadState from '../ui/LoadState.vue'
import TrailBar from '../ui/TrailBar.vue'
import NotFoundPage from './NotFoundPage.vue'

const route = useRoute()
const router = useRouter()
const name = String(route.query.name ?? '')
const form = reactive<{ priority: number | '' }>({ priority: 1 })
const { errors, show, clear, fail } = useErrors()
const unsaved = useUnsaved(() => form)
const { data, message, missing, reload } = useLoad(async () => {
  const node = await api.node(name)
  form.priority = node.priority
  unsaved.mark()
  return node
})

let saving = false
async function save() {
  if (saving) return
  const x = form.priority
  if (show(x !== '' && Number.isInteger(x) && x >= 0 && x <= 1000 ? {} : { priority: '请填写 0 到 1000 之间的整数' })) return
  saving = true
  try {
    await api.editNode(name, form.priority)
    unsaved.mark()
    toast('ok', `节点 ${name} 已保存`)
    await router.push('/nodes')
  } catch (e) {
    fail(e, '节点没有保存成功')
  } finally { saving = false }
}
</script>

<template>
  <NotFoundPage v-if="missing || data?.type === 'master'" />
  <template v-else>
    <TrailBar :up="[['节点管理', '/nodes']]" at="编辑节点" />
    <div class="head"><h1>编辑节点</h1><div class="row"><BackLink to="/nodes" /><button v-if="data" type="submit" form="node" class="btn primary">保存节点</button></div></div>
    <section v-if="!data" class="card"><LoadState :message="message" @retry="reload()" /></section>
    <div v-else class="split">
      <form id="node" class="card wide" novalidate @submit.prevent="save">
        <div class="grid-2">
          <FormField v-slot="f" label="节点名称"><input v-bind="f" :value="data.name" class="input" type="text" readonly /></FormField>
          <FormField v-slot="f" label="主机名"><input v-bind="f" :value="data.machine" class="input" type="text" readonly /></FormField>
          <FormField v-slot="f" label="主机 ID"><input v-bind="f" :value="data.machineId ?? '-'" class="input" type="text" readonly /></FormField>
          <FormField v-slot="f" label="主机地址"><input v-bind="f" :value="`${data.protocol}://${data.host}`" class="input" type="text" readonly /></FormField>
          <FormField v-slot="f" label="任务并发量" tip="这个节点能同时执行任务的最大数量。"><input v-bind="f" :value="data.maxConcurrency" class="input" type="text" readonly /></FormField>
          <FormField v-slot="f" label="权重" tip="有多个可用节点时，系统按权重随机挑选。数字越大，被选中的机会越多；填 0 表示尽量不选。" hint="0 到 1000" :error="errors.priority"><input v-bind="f" v-model.number="form.priority" class="input" type="number" min="0" max="1000" @input="clear('priority')" /></FormField>
        </div>
      </form>
      <section class="card sea side">
        <div class="text">
          <h2>为什么只能改权重？</h2>
          <p>名称、地址和并发量由 worker 自己的配置决定。要修改它们，请改那台机器上的配置，再重启 worker 程序。</p>
          <p>权重保存后马上生效，节点重启后也会保留。</p>
        </div>
        <div class="sand" />
      </section>
    </div>
  </template>
</template>

<style scoped>
.split > .card.side { gap: 0; }
.text { padding: 20px; }
p { margin-top: 6px; }
.sand { height: 48px; background: var(--sand); }
</style>
