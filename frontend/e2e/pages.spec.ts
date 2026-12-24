import { call, dialog, expect, fits, fromNow, removeTask, runResult, shoot, taskForm, test, unique } from './fixtures'
import { SHOTS, TARGET } from './env'

/** Opens every page with data in it, checks its heading and layout, and takes the pictures */
const made = { tasks: [] as string[], delayed: [] as string[], user: 0 }
let ok = ''
let failed = ''
let stopped = ''

test.beforeAll(async ({ playwright, baseURL, target }) => {
  test.setTimeout(90_000)
  target.ok = false
  const { STATE } = await import('./env')
  const request = await playwright.request.newContext({ baseURL, storageState: STATE })
  const me = await call<{ id: number }>(request, 'get', 'session')
  const add = async (form: object) => {
    const { id } = await call<{ id: string }>(request, 'post', 'tasks', taskForm(form))
    made.tasks.push(id)
    return id
  }
  ok = await add({ title: '库存快照同步', url: `${TARGET}/ok?stock`, cron: '0 0/5 * * * ?', remark: '把各仓库的库存汇总到报表库', body: '{"warehouse":"all"}', headers: [{ key: 'X-Source', value: 'schedule-master', remark: '来源标识' }], params: [{ key: 'batch', value: '500', remark: '每批数量' }], keepers: [me.id] })
  failed = await add({ title: '物流轨迹拉取', url: `${TARGET}/broken?track`, cron: '0 0 * * * ?', keepers: [me.id] })
  stopped = await add({ title: '年度数据迁移', url: `${TARGET}/ok?move`, runLoop: false, startDate: '2030-01-01 02:00:00', runNow: false })
  const paused = await add({ title: '会员积分过期清理', url: `${TARGET}/ok?points`, cron: '0 30 1 * * ?' })
  await call(request, 'post', `tasks/${paused}/pause`, {})
  // A task does not run twice at the same time
  for (const count of [1, 2, 3]) { await call(request, 'post', `tasks/${ok}/run`, {}); await runResult(request, ok, count) }
  await call(request, 'post', `tasks/${failed}/run`, {})
  expect(await runResult(request, failed)).toBe(2)

  const later = (seconds: number) => ({ delaySeconds: seconds, delayTime: fromNow(seconds) })
  for (const [topic, key, seconds, url] of [['超时取消订单', 'SO20261222-4471', 1500, '/ok'], ['超时取消订单', 'SO20261222-4480', 2900, '/ok'], ['支付提醒', 'SO20261222-4452', 900, '/ok'], ['支付提醒', 'SO20261222-4402', 1, '/ok'], ['推送发货通知', 'SO20261222-4390', 86400, '/ok']] as const) {
    const { id } = await call<{ id: string }>(request, 'post', 'delayed-tasks', { sourceApp: '订单中心', topic, contentKey: key, ...later(seconds), notifyUrl: `${TARGET}${url}`, contentType: 'application/json', body: `{"orderNo":"${key}"}`, bodyParams: [], workers: ['worker1', 'worker2'] })
    made.delayed.push(id)
  }
  const user = unique('ops')
  await call(request, 'post', 'users', { userName: user, password: 'secret-1', realName: '运维值班', phone: '13800000002', email: 'ops@example.com' })
  made.user = (await call<{ rows: { id: number }[] }>(request, 'get', `users?name=${user}&page=1&size=10`)).rows[0]!.id
  await request.dispose()
})

test.afterAll(async ({ playwright, baseURL }) => {
  const { STATE } = await import('./env')
  const request = await playwright.request.newContext({ baseURL, storageState: STATE })
  for (const id of made.tasks) await removeTask(request, id)
  for (const id of made.delayed) await request.post(`/console-api/delayed-tasks/${id}/void`, { data: {} })
  if (made.user) await request.delete(`/console-api/users/${made.user}`)
  await request.dispose()
})

const PAGES: [name: string, path: () => string, heading: RegExp][] = [
  ['01-仪表盘', () => '/', /^今天已运行 [\d,]+ 次/],
  ['02-任务列表', () => '/tasks', /个任务/],
  ['03-创建任务', () => '/tasks/new', /^创建任务$/],
  ['04-任务详情', () => `/tasks/${ok}`, /^库存快照同步/],
  ['05-编辑任务', () => `/tasks/${stopped}/edit`, /^编辑任务$/],
  ['06-运行日志-成功', () => `/tasks/${ok}/logs`, /的运行日志$/],
  ['07-运行日志-失败', () => `/tasks/${failed}/logs`, /的运行日志$/],
  ['08-延时任务', () => '/delayed', /^延时任务$/],
  ['09-创建延时任务', () => '/delayed/new', /^创建延时任务$/],
  ['10-延时任务详情', () => `/delayed/${made.delayed[3]}`, /^支付提醒$/],
  ['11-系统日志', () => '/logs', /^系统日志$/],
  ['12-清理日志', () => '/logs/clear', /^清理日志$/],
  ['13-节点管理', () => '/nodes', /^节点管理$/],
  ['15-编辑节点', () => '/nodes/edit?name=worker1', /^编辑节点$/],
  ['16-账号管理', () => '/users', /^账号管理$/],
  ['17-创建用户', () => '/users/new', /^创建用户$/],
  ['18-编辑用户', () => `/users/${made.user}`, /^编辑用户$/],
  ['19-系统设置', () => '/settings', /^系统设置$/],
  ['20-修改密码', () => '/password', /^修改密码$/],
  ['23-找不到页面', () => '/no/such/page', /^找不到这个页面$/],
]

for (const [size, folder, viewport] of [['桌面', 'desktop', { width: 1440, height: 900 }], ['宽屏', 'wide', { width: 1920, height: 1080 }], ['手机', 'mobile', { width: 390, height: 844 }]] as const) {
  test(`${size}上每个页面都能打开，内容不超出屏幕`, async ({ page }) => {
    test.setTimeout(180_000)
    await page.setViewportSize(viewport)
    for (const [name, path, heading] of PAGES) {
      await test.step(name, async () => {
        await page.goto(path())
        await expect(page.getByRole('heading', { level: 1 })).toHaveText(heading)
        await expect(page.locator('.outline')).toHaveCount(0)
        await page.waitForLoadState('networkidle')
        await expect(page.getByText('加载失败')).toHaveCount(0)
        await shoot(page, `${folder}/${name}`)
        await fits(page)
      })
    }
    await page.goto('/')
    await page.getByLabel(/的账号菜单$/).click()
    await page.screenshot({ path: `${SHOTS}/${folder}/29-账号菜单.png`, animations: 'disabled' })
    await page.getByLabel(/的账号菜单$/).click()
    for (const [name, title] of [['21-关于产品', '关于产品'], ['22-新变化', '新变化']] as const) {
      await page.getByLabel(/的账号菜单$/).click()
      await page.getByRole('button', { name: title }).click()
      await expect(dialog(page).getByRole('heading', { level: 2 })).toHaveText(title)
      await page.screenshot({ path: `${SHOTS}/${folder}/${name}.png`, animations: 'disabled' })
      await fits(page)
      await dialog(page).getByRole('button', { name: '关闭' }).last().click()
    }
  })

  test(`${size}上的登录页`, async ({ browser, baseURL }) => {
    const context = await browser.newContext({ baseURL, viewport, storageState: undefined })
    const page = await context.newPage()
    await page.goto('/login')
    await expect(page.getByRole('heading', { name: '登录' })).toBeVisible()
    await shoot(page, `${folder}/00-登录`)
    await fits(page)
    await context.close()
  })
}
