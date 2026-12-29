import { leavePage } from './lib/feedback'
import { createRouter, createWebHistory, type RouteRecordRaw } from 'vue-router'
import { loadSession, session } from './lib/session'
import { whenSignedOut } from './lib/http'

const page = (path: string, title: string, component: RouteRecordRaw['component'], nav = ''): RouteRecordRaw =>
  ({ path, component: component!, meta: { title, nav } })

/** Addresses of the pages before 3.0, which may still be bookmarked */
const old: RouteRecordRaw[] = Object.entries({
  '/console': '/', '/console/index': '/', '/console/home': '/',
  '/login/index': '/login',
  '/schedule': '/tasks', '/schedule/index': '/tasks', '/schedule/create': '/tasks/new',
  '/delayedtask': '/delayed', '/delayedtask/index': '/delayed', '/delayedtask/create': '/delayed/new',
  '/system/node': '/nodes', '/system/log': '/logs', '/system/clearlog': '/logs/clear', '/system/config': '/settings',
  '/account': '/users', '/account/index': '/users',
}).map(([path, redirect]) => ({ path, redirect }))

for (const [path, target] of [['/schedule/detail', ''], ['/schedule/edit', '/edit'], ['/schedule/tracelog', '/logs']] as const) {
  old.push({ path, redirect: (to) => ({ path: `/tasks/${to.query.sid ?? to.query.id ?? ''}${target}`, query: {} }) })
}

/** The part of the page that scrolls, and how far it was scrolled at each place in the history */
const body = () => document.getElementById('body')
const places = new Map<number, number>()
let at = 0
function scrollTo(top: number) {
  const el = body()
  if (el) el.scrollTop = top
  return !!el && Math.abs(el.scrollTop - top) < 2
}

/** The content comes after the page does, so try again for a moment, but never against the person who scrolls */
let stop = () => {}
function settle(done: () => boolean) {
  stop()
  const end = performance.now() + 2000
  const events = ['wheel', 'touchstart', 'pointerdown', 'keydown']
  let frame = 0
  stop = () => { cancelAnimationFrame(frame); for (const x of events) removeEventListener(x, stop, true) }
  for (const x of events) addEventListener(x, stop, { capture: true, passive: true })
  const attempt = () => { if (done() || performance.now() > end) stop(); else frame = requestAnimationFrame(attempt) }
  attempt()
}

export const router = createRouter({
  history: createWebHistory(),
  routes: [
    page('/', '仪表盘', () => import('./pages/DashboardPage.vue'), '/'),
    page('/tasks', '任务列表', () => import('./pages/TasksPage.vue'), '/tasks'),
    page('/tasks/new', '创建任务', () => import('./pages/TaskFormPage.vue'), '/tasks'),
    page('/tasks/:id', '任务详情', () => import('./pages/TaskPage.vue'), '/tasks'),
    page('/tasks/:id/edit', '编辑任务', () => import('./pages/TaskFormPage.vue'), '/tasks'),
    page('/tasks/:id/logs', '运行日志', () => import('./pages/TaskLogPage.vue'), '/tasks'),
    page('/delayed', '延时任务', () => import('./pages/DelayedPage.vue'), '/delayed'),
    page('/delayed/new', '创建延时任务', () => import('./pages/DelayedFormPage.vue'), '/delayed'),
    page('/delayed/:id', '延时任务详情', () => import('./pages/DelayedTaskPage.vue'), '/delayed'),
    page('/logs', '系统日志', () => import('./pages/LogsPage.vue'), '/logs'),
    page('/logs/clear', '清理日志', () => import('./pages/ClearLogsPage.vue'), '/logs'),
    page('/nodes', '节点管理', () => import('./pages/NodesPage.vue'), '/nodes'),
    page('/nodes/edit', '编辑节点', () => import('./pages/NodeFormPage.vue'), '/nodes'),
    page('/users', '账号管理', () => import('./pages/UsersPage.vue'), '/users'),
    page('/users/new', '创建用户', () => import('./pages/UserFormPage.vue'), '/users'),
    page('/users/:id', '编辑用户', () => import('./pages/UserFormPage.vue'), '/users'),
    page('/settings', '系统设置', () => import('./pages/SettingsPage.vue'), '/settings'),
    page('/password', '修改密码', () => import('./pages/PasswordPage.vue')),
    { path: '/login', component: () => import('./pages/LoginPage.vue'), meta: { title: '登录', open: true } },
    ...old,
    page('/:rest(.*)*', '找不到页面', () => import('./pages/NotFoundPage.vue')),
  ],
  scrollBehavior(to, from, saved) {
    if (saved) settle(() => scrollTo(places.get(at) ?? 0))
    else if (to.hash) settle(() => { const el = document.getElementById(decodeURIComponent(to.hash.slice(1))); el?.scrollIntoView(); return !!el })
    else if (to.path !== from.path) settle(() => scrollTo(0))
    return false
  },
})

router.beforeEach(async (to) => {
  places.set(at, body()?.scrollTop ?? 0)
  let user
  try {
    user = await loadSession()
  } catch {
    // The master cannot be reached. Open the page anyway; it says so and offers to try again.
    return true
  }
  if (!user && !to.meta.open) return { path: '/login', query: to.fullPath === '/' ? {} : { from: to.fullPath } }
  if (user?.mustChangePassword && to.path !== '/password') return '/password'
  if (user && to.path === '/login') return '/'
  return true
})

router.afterEach((to, from) => {
  at = Number(history.state?.position ?? 0)
  document.title = `${to.meta.title} - ScheduleMaster`
  if (to.path !== from.path) leavePage()
  // Tell people who listen to the page that it changed
  if (from.matched.length && to.path !== from.path) requestAnimationFrame(() => document.querySelector<HTMLElement>('main')?.focus({ preventScroll: true }))
})

whenSignedOut(() => {
  const was = session.value
  session.value = null
  const at = router.currentRoute.value
  if (was && at.path !== '/login') void router.push({ path: '/login', query: { from: at.fullPath, expired: '1' } })
})

// After an upgrade the old page asks for files that are gone
router.onError((error, to) => {
  if (/dynamically imported module|Importing a module script|preload CSS/i.test(String(error)) && sessionStorage.getItem('reloaded') !== to.fullPath) {
    sessionStorage.setItem('reloaded', to.fullPath)
    location.assign(to.fullPath)
  }
})
