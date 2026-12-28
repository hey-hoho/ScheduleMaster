<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch, type Component } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import crab from '../assets/icon.png'
import wordmark from '../assets/logo-white.png'
import { api } from '../lib/api'
import { ask, report } from '../lib/feedback'
import { session } from '../lib/session'
import { clockText, now } from '../lib/time'
import AboutProduct from './AboutProduct.vue'
import ChangeList from './ChangeList.vue'
import LineIcon from './LineIcon.vue'

const NAV = [['/', '仪表盘'], ['/tasks', '任务列表'], ['/delayed', '延时任务'], ['/logs', '系统日志'], ['/nodes', '节点管理'], ['/users', '账号管理'], ['/settings', '系统设置']] as const
const route = useRoute()
const router = useRouter()
const menu = ref<HTMLDetailsElement>()
const nav = ref<HTMLElement>()

const close = () => { if (menu.value) menu.value.open = false }
watch(() => route.path, async () => {
  close()
  await nextTick()
  // The menu scrolls sideways on a narrow screen
  const bar = nav.value
  const link = bar?.querySelector<HTMLElement>('[aria-current]')
  if (bar && link) bar.scrollLeft = link.offsetLeft - bar.offsetLeft - (bar.clientWidth - link.offsetWidth) / 2
}, { immediate: true })

const name = computed(() => session.value?.realName || session.value?.userName || '')
const face = computed(() => name.value.slice(0, 1).toUpperCase())

// A click on something that takes no focus closes the menu too
const outside = (e: PointerEvent) => { if (!menu.value?.contains(e.target as Node)) close() }
onMounted(() => document.addEventListener('pointerdown', outside))
onBeforeUnmount(() => document.removeEventListener('pointerdown', outside))

function escape() {
  if (!menu.value?.open) return
  close()
  menu.value.querySelector('summary')?.focus()
}

function leave(e: FocusEvent) {
  if (e.relatedTarget && !menu.value?.contains(e.relatedTarget as Node)) close()
}

function tell(title: string, body: Component, width: string) {
  close()
  // Where the focus returns to when the dialog closes
  menu.value?.querySelector('summary')?.focus()
  void ask({ title, body, width, cancel: false, ok: '关闭' })
}

async function signOut() {
  try {
    await api.logout()
  } catch (e) {
    return report(e, '没有退出成功')
  }
  session.value = null
  await router.push('/login')
}
</script>

<template>
  <a class="skip" href="#main">跳到正文</a>
  <header>
    <RouterLink to="/" class="brand" aria-label="ScheduleMaster 首页">
      <img :src="crab" alt="" width="34" height="34" />
      <span class="wordmark"><img :src="wordmark" alt="" /></span>
    </RouterLink>
    <nav v-if="!session?.mustChangePassword" ref="nav" aria-label="主导航">
      <RouterLink v-for="[to, text] in NAV" :key="to" :to="to" :aria-current="route.meta.nav === to ? 'page' : undefined" active-class="" exact-active-class="">{{ text }}</RouterLink>
    </nav>
    <div class="right">
      <span v-if="session" class="version" :aria-label="`当前版本 ${session.version}`">v{{ session.version }}</span>
      <span class="clock" title="服务器时间">{{ clockText(now) }}</span>
      <details v-if="session" ref="menu" @focusout="leave" @keydown.esc="escape">
        <summary :aria-label="`${session.userName} 的账号菜单`">
          <span class="face" aria-hidden="true">{{ face }}</span>
          <span class="who">{{ name }}</span>
          <svg class="arrow" width="12" height="12" viewBox="0 0 12 12" aria-hidden="true"><path d="M2 4l4 4 4-4" fill="none" stroke="currentColor" stroke-width="1.8" /></svg>
        </summary>
        <div class="menu pop">
          <div class="me">
            <span class="face large" aria-hidden="true">{{ face }}</span>
            <div><strong>{{ name }}</strong><span class="small">{{ session.email || `用户名 ${session.userName}` }}</span></div>
          </div>
          <div class="items">
            <RouterLink to="/password"><LineIcon name="key" />修改密码</RouterLink>
            <button type="button" @click="tell('关于产品', AboutProduct, '960px')"><LineIcon name="info" />关于产品</button>
            <button type="button" @click="tell('新变化', ChangeList, '760px')"><LineIcon name="news" />新变化<span class="tag">v{{ session.version }}</span></button>
          </div>
          <div class="items"><button type="button" class="out" @click="signOut"><LineIcon name="out" />退出账号</button></div>
        </div>
      </details>
    </div>
  </header>
</template>

<style scoped>
.skip { position: absolute; left: 16px; top: -60px; z-index: 70; padding: 10px 16px; border-radius: 7px; background: var(--yellow); color: var(--navy); font-weight: 700; }
.skip:focus { top: 12px; }
header { background: var(--navy); color: #fff; display: flex; flex-wrap: wrap; align-items: center; gap: 12px 32px; padding: 0 var(--edge); min-height: 56px; }
.brand { display: flex; align-items: center; gap: 6px; }
.brand > img { object-fit: contain; }
/* The picture of the name has the crab on its left, which stands beside it already */
.wordmark { display: block; overflow: hidden; height: 32px; }
.wordmark img { height: 32px; width: auto; margin-left: -32px; }
nav { display: flex; flex-wrap: wrap; gap: 4px; flex: 1 1 auto; }
nav a { padding: 8px 14px; border-radius: 7px; text-decoration: none; color: #dce4f7; white-space: nowrap; }
nav a:hover { background: var(--navy-2); color: #fff; }
nav a[aria-current] { background: var(--yellow); color: var(--navy); font-weight: 700; }
.right { display: flex; align-items: center; gap: 18px; margin-left: auto; }
.version { font-family: var(--num); font-size: 13px; font-weight: 600; line-height: 22px; padding: 0 8px; border-radius: 4px; background: var(--navy-2); color: #dce4f7; }
.clock { font-family: var(--num); font-size: 18px; font-weight: 600; font-variant-numeric: tabular-nums; }
details { position: relative; }
summary { list-style: none; display: flex; align-items: center; gap: 8px; padding: 4px 10px 4px 4px; border-radius: 20px; }
summary:hover, details[open] summary { background: var(--navy-2); }
details[open] .arrow { transform: rotate(180deg); }
summary::-webkit-details-marker { display: none; }
.face {
  width: 30px; height: 30px; border-radius: 50%; background: var(--sea); color: var(--navy); display: flex; align-items: center;
  justify-content: center; font-family: var(--num); font-size: 16px; font-weight: 700; line-height: 1;
}
.who { font-weight: 500; max-width: 10em; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.menu {
  position: absolute; right: 0; top: 50px; z-index: 30; width: 248px; overflow: hidden; background: #fff; color: var(--navy);
  border-radius: 10px; box-shadow: 0 0 0 1px rgba(20, 34, 79, 0.08), 0 12px 32px rgba(20, 34, 79, 0.24);
}
.me { display: flex; align-items: center; gap: 12px; padding: 16px; background: linear-gradient(var(--sea) calc(100% - 6px), var(--sand) 0); padding-bottom: 20px; }
.me > div { min-width: 0; }
.me strong, .me .small { display: block; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.me strong { font-size: 15px; }
.me .small { color: var(--navy); }
.face.large { flex: none; width: 40px; height: 40px; font-size: 20px; background: var(--navy); color: #fff; }
.items { padding: 6px; }
.items + .items { border-top: 1px solid var(--line); }
.items > * {
  display: flex; align-items: center; gap: 12px; width: 100%; min-height: var(--button); padding: 0 10px; border: 0; border-radius: 6px;
  background: none; color: var(--navy); text-decoration: none; text-align: left;
}
.items svg { color: var(--muted); }
.items > *:hover { background: var(--page); }
.items > *:hover svg { color: inherit; }
.items > .out:hover { background: #fbe6e2; color: var(--danger); }
.tag { margin-left: auto; font-family: var(--num); font-size: 12px; font-weight: 600; line-height: 20px; padding: 0 7px; border-radius: 4px; background: var(--pale); }
/* Too narrow for everything in one row: the menu gets its own */
@media (max-width: 1160px) {
  header { padding-block: 10px; gap: 10px 12px; }
  nav a { padding-block: 10px; }
  nav { order: 3; flex: 1 1 100%; flex-wrap: nowrap; overflow-x: auto; scrollbar-width: none; }
}
@media (max-width: 480px) { .clock, .wordmark { display: none; } }
</style>
