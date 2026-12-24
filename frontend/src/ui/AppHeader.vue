<script setup lang="ts">
import { nextTick, ref, watch, type Component } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import crab from '../assets/icon.png'
import wordmark from '../assets/logo-white.png'
import { api } from '../lib/api'
import { ask, report } from '../lib/feedback'
import { session } from '../lib/session'
import { clockText, now } from '../lib/time'
import AboutProduct from './AboutProduct.vue'
import ChangeList from './ChangeList.vue'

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

function leave(e: FocusEvent) {
  if (e.relatedTarget && !menu.value?.contains(e.relatedTarget as Node)) close()
}

function tell(title: string, body: Component) {
  close()
  // Where the focus returns to when the dialog closes
  menu.value?.querySelector('summary')?.focus()
  void ask({ title, body, width: '760px', cancel: false, ok: '关闭' })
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
    <nav ref="nav" aria-label="主导航">
      <RouterLink v-for="[to, text] in NAV" :key="to" :to="to" :aria-current="route.meta.nav === to ? 'page' : undefined" active-class="" exact-active-class="">{{ text }}</RouterLink>
    </nav>
    <div class="right">
      <span v-if="session" class="version" :aria-label="`当前版本 ${session.version}`">v{{ session.version }}</span>
      <span class="clock" title="服务器时间">{{ clockText(now) }}</span>
      <details v-if="session" ref="menu" @focusout="leave" @keydown.esc="close">
        <summary :aria-label="`${session.userName} 的账号菜单`">
          <span class="face" aria-hidden="true">{{ (session.realName || session.userName).slice(0, 1).toUpperCase() }}</span>
          <span class="who">{{ session.realName || session.userName }}</span>
          <svg width="12" height="12" viewBox="0 0 12 12" aria-hidden="true"><path d="M2 4l4 4 4-4" fill="none" stroke="currentColor" stroke-width="1.8" /></svg>
        </summary>
        <div class="menu">
          <RouterLink to="/password">修改密码</RouterLink>
          <button type="button" @click="tell('关于产品', AboutProduct)">关于产品</button>
          <button type="button" @click="tell('新变化', ChangeList)">新变化</button>
          <button type="button" class="out" @click="signOut">退出账号</button>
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
summary { list-style: none; display: flex; align-items: center; gap: 8px; padding: 4px 0; }
summary::-webkit-details-marker { display: none; }
.face {
  width: 30px; height: 30px; border-radius: 50%; background: var(--sea); color: var(--navy); display: flex; align-items: center;
  justify-content: center; font-family: var(--num); font-size: 16px; font-weight: 700; line-height: 1;
}
.who { font-weight: 500; max-width: 10em; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.menu {
  position: absolute; right: 0; top: 46px; z-index: 30; width: 168px; background: #fff; border: 1px solid var(--line-2);
  border-radius: 8px; padding: 6px 0; box-shadow: 0 8px 20px rgba(20, 34, 79, 0.18);
}
.menu > * { display: block; width: 100%; padding: 8px 16px; color: var(--navy); text-decoration: none; text-align: left; border: 0; background: none; }
.menu > *:hover { background: var(--page); }
.menu .out { border-top: 1px solid var(--line); margin-top: 6px; padding-top: 12px; }
/* Too narrow for everything in one row: the menu gets its own */
@media (max-width: 1160px) {
  header { padding-block: 10px; gap: 10px 12px; }
  nav a { padding-block: 10px; }
  nav { order: 3; flex: 1 1 100%; flex-wrap: nowrap; overflow-x: auto; scrollbar-width: none; }
}
@media (max-width: 480px) { .clock, .wordmark { display: none; } }
</style>
