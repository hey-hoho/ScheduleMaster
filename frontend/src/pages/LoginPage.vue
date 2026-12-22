<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import crab from '../assets/icon.png'
import logo from '../assets/logo-black.png'
import { api } from '../lib/api'
import { messageOf } from '../lib/feedback'
import { session } from '../lib/session'
import FormField from '../ui/FormField.vue'
import InlineAlert from '../ui/InlineAlert.vue'
import KindIcon from '../ui/KindIcon.vue'

const route = useRoute()
const router = useRouter()
const form = reactive({ userName: '', password: '' })
const errors = reactive({ userName: '', password: '' })
const failed = ref('')
const busy = ref(false)
/** Only pages of this console */
const target = computed(() => { const from = String(route.query.from ?? ''); return /^\/(?![/\\])/.test(from) ? from : '/' })
/** Marks of a day in the sand; the crab stands at the present */
const TICKS = Array.from({ length: 48 }, (_, i) => `M${i * 30 + 15} ${i % 4 ? 16 : 6}V40`)

const box = ref<HTMLFormElement>()
const focus = (type: string) => box.value?.querySelector<HTMLElement>(`input[type=${type}]`)?.focus()

async function submit() {
  if (busy.value) return
  failed.value = ''
  errors.userName = form.userName.trim() ? '' : '请填写用户名'
  errors.password = form.password ? '' : '请填写密码'
  if (errors.userName || errors.password) return focus(errors.userName ? 'text' : 'password')
  busy.value = true
  try {
    session.value = await api.login(form.userName.trim(), form.password)
    await router.replace(target.value)
  } catch (e) {
    failed.value = messageOf(e)
    form.password = ''
    focus('password')
  } finally { busy.value = false }
}
</script>

<template>
  <div class="login">
    <section class="sea">
      <div class="text"><img :src="logo" alt="ScheduleMaster" class="logo" /><p>每个任务，<br />都在该跑的时候跑</p></div>
      <div>
        <img :src="crab" alt="" class="crab" width="190" height="190" />
        <div class="sand" aria-hidden="true">
          <svg viewBox="0 0 1440 40" preserveAspectRatio="none"><path v-for="(d, i) in TICKS" :key="i" :d="d" :stroke="i < 26 ? '#14224F' : '#B39A4E'" stroke-width="2" vector-effect="non-scaling-stroke" /></svg>
          <div><span v-for="h in ['00:00', '06:00', '12:00', '18:00', '24:00']" :key="h">{{ h }}</span></div>
        </div>
      </div>
    </section>
    <main>
      <form ref="box" novalidate @submit.prevent="submit">
        <h1>登录</h1>
        <InlineAlert v-if="failed" kind="err" title="登录没有成功" :text="failed" />
        <InlineAlert v-else-if="route.query.expired" title="登录已失效" text="请重新登录，登录后会回到刚才的页面。" />
        <FormField v-slot="f" label="用户名" :error="errors.userName"><input v-bind="f" v-model="form.userName" class="input" type="text" maxlength="50" autocomplete="username" autofocus @input="errors.userName = ''" /></FormField>
        <FormField v-slot="f" label="密码" :error="errors.password"><input v-bind="f" v-model="form.password" class="input" type="password" maxlength="50" autocomplete="current-password" @input="errors.password = ''" /></FormField>
        <button type="submit" class="btn primary go" :aria-disabled="busy"><KindIcon v-if="busy" kind="load" :size="16" />{{ busy ? '正在登录…' : '登录' }}</button>
        <p class="muted">忘记密码时，请联系管理员重置。</p>
      </form>
    </main>
  </div>
</template>

<style scoped>
.login { min-height: 100vh; display: flex; flex-wrap: wrap; }
.sea { flex: 1.4 1 480px; min-width: 0; background: var(--sea); display: flex; flex-direction: column; justify-content: space-between; }
.text { padding: 48px 48px 24px; }
.logo { height: 52px; width: auto; max-width: 100%; object-fit: contain; object-position: left; }
.text p { margin-top: 32px; font-size: 40px; line-height: 1.35; font-weight: 700; }
.crab { margin-left: min(52%, calc(100% - 200px)); opacity: 1; }
.sand { background: var(--sand); padding: 18px 48px 28px; }
.sand svg { display: block; width: 100%; height: 40px; }
.sand div { display: flex; justify-content: space-between; margin-top: 6px; font: 600 14px/1.5 var(--num); }
main { flex: 1 1 380px; min-width: 0; background: #fff; padding: 48px 32px; display: flex; justify-content: center; align-items: center; }
form { width: 100%; max-width: 360px; display: flex; flex-direction: column; gap: 22px; }
.go { height: 48px; font-size: 16px; }
@media (max-width: 899px) {
  .text { padding: 24px 24px 0; }
  .text p { margin-top: 12px; font-size: 24px; }
  .crab { width: 110px; height: 110px; }
  .sand { padding: 10px 24px 14px; }
  .login { flex-direction: column; }
  .sea, main { flex: none; }
  main { flex: 1; align-items: flex-start; padding: 32px 24px; }
}
</style>
