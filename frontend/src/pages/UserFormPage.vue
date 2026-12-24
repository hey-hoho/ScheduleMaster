<script setup lang="ts">
import { reactive } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../lib/api'
import { toast } from '../lib/feedback'
import { session } from '../lib/session'
import { useErrors, useLoad, useUnsaved } from '../lib/use'
import BackLink from '../ui/BackLink.vue'
import FormField from '../ui/FormField.vue'
import LoadState from '../ui/LoadState.vue'
import TrailBar from '../ui/TrailBar.vue'
import NotFoundPage from './NotFoundPage.vue'

const id = useRoute().params.id as string | undefined
const router = useRouter()
const form = reactive({ userName: '', password: '', realName: '', phone: '', email: '' })
const { errors, show, clear, fail } = useErrors()
const unsaved = useUnsaved(() => form)
const { data, message, missing, reload } = useLoad(async () => {
  if (id) { const u = await api.user(id); Object.assign(form, { userName: u.userName, realName: u.realName, phone: u.phone ?? '', email: u.email ?? '' }) }
  unsaved.mark()
  return true
})

let saving = false
async function save() {
  if (saving) return
  const found: Record<string, string> = {}
  if (!form.userName.trim()) found.userName = '请填写用户名'
  if (!id && !form.password) found.password = '请填写密码'
  if (!form.realName.trim()) found.realName = '请填写姓名'
  if (show(found)) return
  saving = true
  try {
    await (id ? api.editUser(id, form) : api.addUser(form))
    unsaved.mark()
    if (session.value && id === String(session.value.id)) session.value = { ...session.value, realName: form.realName.trim(), email: form.email.trim() }
    toast('ok', `用户“${form.realName.trim()}”已保存`)
    await router.push('/users')
  } catch (e) {
    fail(e, '用户没有保存成功')
  } finally { saving = false }
}
</script>

<template>
  <NotFoundPage v-if="missing" />
  <template v-else>
    <TrailBar :up="[['账号管理', '/users']]" :at="id ? '编辑用户' : '创建用户'" />
    <div class="head"><h1>{{ id ? '编辑用户' : '创建用户' }}</h1><div class="row"><BackLink to="/users" /><button v-if="data" type="submit" form="user" class="btn primary">保存用户</button></div></div>
    <section v-if="!data" class="card"><LoadState :message="message" @retry="reload()" /></section>
    <div v-else class="split">
      <form id="user" class="card wide" novalidate autocomplete="off" @submit.prevent="save">
        <div class="grid-2">
          <FormField v-slot="f" label="用户名" :hint="id ? '创建后不能修改' : '创建后不能修改，最多 20 个字符'" :error="errors.userName"><input v-bind="f" v-model="form.userName" class="input" type="text" maxlength="20" autocomplete="off" :readonly="!!id" @input="clear('userName')" /></FormField>
          <FormField v-if="!id" v-slot="f" label="密码" hint="最多 20 个字符" :error="errors.password"><input v-bind="f" v-model="form.password" class="input" type="password" maxlength="20" autocomplete="new-password" @input="clear('password')" /></FormField>
          <FormField v-slot="f" label="姓名" :error="errors.realName"><input v-bind="f" v-model="form.realName" class="input" type="text" maxlength="50" @input="clear('realName')" /></FormField>
          <FormField v-slot="f" label="联系电话" :error="errors.phone"><input v-bind="f" v-model="form.phone" class="input" type="tel" maxlength="15" @input="clear('phone')" /></FormField>
          <FormField v-slot="f" label="邮箱" hint="任务告警会发到这个邮箱" :error="errors.email"><input v-bind="f" v-model="form.email" class="input" type="email" maxlength="100" @input="clear('email')" /></FormField>
        </div>
      </form>
      <section class="card side"><h2>要让这个人接收告警？</h2><p class="muted">先填写邮箱，再到任务里把他们设为监护人。没有邮箱的用户收不到告警邮件。</p></section>
    </div>
  </template>
</template>

<style scoped>.split > .card.side { gap: 8px; }</style>
