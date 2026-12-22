<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref } from 'vue'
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
/** Marks of a day in the sand. The crab walks along them, and those it has passed are dark. */
const TICKS = Array.from({ length: 48 }, (_, i) => `M${i * 30 + 15} ${i % 4 ? 16 : 6}V40`).join('')

/** Now and then the crab says which task is due. These are examples: nobody is signed in yet. */
const NAMES = ['订单超时关闭', '库存快照同步', '每日对账', '物流轨迹拉取', '会员积分清理', '销售日报生成', '数据库备份', '优惠券到期提醒']
const SAYING = 2800
/** It stands still for the first part of that */
const STANDING = 1000
const standing = ref(false)
const said = ref('')
let timer: ReturnType<typeof setTimeout> | undefined
let last = ''
function pause() {
  said.value = ''
  timer = setTimeout(say, 800 + Math.random() * 2700)
}
function say() {
  const others = NAMES.filter((x) => x !== last)
  said.value = last = others[Math.floor(Math.random() * others.length)]!
  standing.value = true
  timer = setTimeout(() => {
    standing.value = false
    timer = setTimeout(pause, SAYING - STANDING)
  }, STANDING)
}
onMounted(pause)
onBeforeUnmount(() => clearTimeout(timer))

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
      <div class="beach" :class="{ standing }" aria-hidden="true">
        <div class="walker">
          <img :src="crab" alt="" />
          <template v-if="said"><i class="air" /><i class="air" /></template>
          <div class="lean"><span v-if="said" class="said">{{ said }}</span></div>
        </div>
        <div class="sand">
          <div class="ruler"><svg v-for="part in ['ahead', 'passed']" :key="part" :class="part" viewBox="0 0 1440 40" preserveAspectRatio="none"><path :d="TICKS" stroke-width="2" vector-effect="non-scaling-stroke" /></svg></div>
          <div class="hours"><span v-for="h in ['00:00', '06:00', '12:00', '18:00', '24:00']" :key="h">{{ h }}</span></div>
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
/* The crab and the edge of the dark marks move with the same timing, so that the edge stays under the crab */
.beach { --crab: 190px; --pad: 48px; --gap: 12px; --way: calc(100cqw - var(--crab) - 2 * var(--gap)); --edge: calc(var(--crab) / 2 + var(--gap) - var(--pad)); container-type: inline-size; padding-top: 46px; }
.walker { position: relative; width: var(--crab); height: var(--crab); margin: 0 var(--gap) calc(var(--crab) * -0.11); transform: translateX(calc(var(--way) * 0.55)); animation: walk 9s cubic-bezier(0.3, 0.1, 0.7, 0.9) infinite alternate; }
.walker img { display: block; width: 100%; height: 100%; transform-origin: 50% 90%; animation: step 0.36s ease-in-out infinite alternate; }
/* The box leans from the left side of the crab to the right side on the way, so that it never leaves the beach */
.lean { position: absolute; bottom: calc(100% + 2px); left: 55%; transform: translateX(-55%); animation: lean 9s cubic-bezier(0.3, 0.1, 0.7, 0.9) infinite alternate; }
.said { display: block; background: #fff; color: var(--navy); border-radius: 18px; padding: 6px 16px; font-size: 16px; font-weight: 700; white-space: nowrap; transform-origin: 50% 100%; animation: said 2.8s ease-out both; }
.air { position: absolute; left: 50%; border-radius: 50%; background: #fff; animation: said 2.8s ease-out both; }
.air:nth-of-type(1) { width: 8px; height: 8px; top: 19%; margin-left: -5px; }
.air:nth-of-type(2) { width: 13px; height: 13px; top: 6%; margin-left: -2px; animation-delay: 0.08s; }
.sand { background: var(--sand); padding: 18px var(--pad) 28px; }
.ruler { position: relative; height: 40px; }
.ruler svg { position: absolute; inset: 0; width: 100%; height: 100%; }
.ahead { stroke: #b39a4e; }
.passed { stroke: var(--navy); clip-path: inset(0 calc(var(--way) * 0.45 + var(--edge)) 0 0); animation: pass 9s cubic-bezier(0.3, 0.1, 0.7, 0.9) infinite alternate; }
.standing :is(.walker, .walker img, .lean, .passed) { animation-play-state: paused; }
@keyframes walk { 0%, 3% { transform: translateX(0); } 97%, 100% { transform: translateX(var(--way)); } }
@keyframes pass { 0%, 3% { clip-path: inset(0 calc(var(--way) + var(--edge)) 0 0); } 97%, 100% { clip-path: inset(0 var(--edge) 0 0); } }
@keyframes lean { 0%, 3% { left: 0; transform: translateX(0); } 97%, 100% { left: 100%; transform: translateX(-100%); } }
@keyframes said { 0% { opacity: 0; transform: translateY(14px) scale(0.3); } 10%, 88% { opacity: 1; transform: none; } 100% { opacity: 0; transform: translateY(-8px); } }
@keyframes step { from { transform: rotate(-2.5deg); } to { transform: translateY(-3px) rotate(2.5deg); } }
@media (prefers-reduced-motion: reduce) {
  .walker, .walker img, .passed, .lean { animation: none; }
  .said, .air { display: none; }
}
.hours { display: flex; justify-content: space-between; margin-top: 6px; font: 600 14px/1.5 var(--num); }
main { flex: 1 1 380px; min-width: 0; background: #fff; padding: 48px 32px; display: flex; justify-content: center; align-items: center; }
form { width: 100%; max-width: 360px; display: flex; flex-direction: column; gap: 22px; }
.go { height: 48px; font-size: 16px; }
@media (max-width: 899px) {
  .text { padding: 24px 24px 0; }
  .text p { margin-top: 12px; font-size: 24px; }
  .beach { --crab: 110px; --pad: 24px; }
  .said { padding: 5px 14px; font-size: 14px; }
  .sand { padding-block: 10px 14px; }
  .login { flex-direction: column; }
  .sea, main { flex: none; }
  main { flex: 1; align-items: flex-start; padding: 32px 24px; }
}
</style>
