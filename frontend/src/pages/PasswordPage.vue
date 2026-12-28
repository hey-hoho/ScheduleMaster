<script setup lang="ts">
import { reactive } from 'vue'
import { useRouter } from 'vue-router'
import { api } from '../lib/api'
import { ask } from '../lib/feedback'
import { session } from '../lib/session'
import { useErrors } from '../lib/use'
import BackLink from '../ui/BackLink.vue'
import FormField from '../ui/FormField.vue'
import InlineAlert from '../ui/InlineAlert.vue'

const router = useRouter()
const form = reactive({ current: '', password: '', again: '' })
const { errors, show, clear, fail } = useErrors()
let saving = false

async function save() {
  if (saving) return
  const found: Record<string, string> = {}
  if (!form.current) found.current = '请填写当前密码'
  if (!form.password) found.password = '请填写新密码'
  else if (form.password === form.current) found.password = '新密码不能和当前密码相同'
  if (!form.again) found.again = '请再输入一次新密码'
  else if (form.again !== form.password) found.again = '两次输入的新密码不一致'
  if (show(found)) return
  saving = true
  try {
    await api.changePassword(form.current, form.password)
  } catch (e) {
    return fail(e, '密码没有修改成功')
  } finally { saving = false }
  // The server ended the session
  await ask({ kind: 'ok', title: '密码已修改', text: '请用新密码重新登录。', ok: '去登录', cancel: false })
  session.value = null
  await router.push('/login')
}
</script>

<template>
  <div class="head"><h1>修改密码</h1><div class="row"><BackLink v-if="!session?.mustChangePassword" to="/" /><button type="submit" form="password" class="btn primary">保存新密码</button></div></div>
  <InlineAlert v-if="session?.mustChangePassword" kind="warn" title="请先修改初始密码" text="初始密码是公开的，任何人都能用它登录。修改以后才能使用其他功能。" />
  <div class="split">
    <form id="password" class="card wide" novalidate @submit.prevent="save">
      <div class="stack narrow">
        <input type="text" autocomplete="username" :value="session?.userName" hidden readonly />
        <FormField v-slot="f" label="当前密码" :error="errors.current"><input v-bind="f" v-model="form.current" class="input" type="password" maxlength="20" autocomplete="current-password" @input="clear('current')" /></FormField>
        <FormField v-slot="f" label="新密码" hint="最多 20 个字符，不能和当前密码相同" :error="errors.password"><input v-bind="f" v-model="form.password" class="input" type="password" maxlength="20" autocomplete="new-password" @input="clear('password')" /></FormField>
        <FormField v-slot="f" label="再输入一次新密码" :error="errors.again"><input v-bind="f" v-model="form.again" class="input" type="password" maxlength="20" autocomplete="new-password" @input="clear('again')" /></FormField>
      </div>
    </form>
    <section class="card side"><h2>保存以后</h2><p class="muted">当前登录会失效，请用新密码重新登录。忘记当前密码时，请联系管理员在账号管理里重置。</p><p class="muted">开放接口的密钥由密码生成。如果有程序用这个账号调用接口，要一起换成新的密钥。</p></section>
  </div>
</template>

<style scoped>
.narrow { max-width: 440px; }
.split > .card.side { gap: 8px; }
</style>
