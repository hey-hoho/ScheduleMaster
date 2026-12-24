import type { Page } from '@playwright/test'
import { call, expect, fits, fromNow, removeTask, taskForm, test, unique } from './fixtures'
import { TARGET } from './env'

const trail = (page: Page) => page.getByRole('navigation', { name: '面包屑' })
const steps = (page: Page) => trail(page).getByRole('listitem')

let id = ''
const title = unique('面包屑任务')

test.beforeAll(async ({ playwright, baseURL }) => {
  const { STATE } = await import('./env')
  const request = await playwright.request.newContext({ baseURL, storageState: STATE })
  id = (await call<{ id: string }>(request, 'post', 'tasks', taskForm({ title, url: `${TARGET}/ok`, runNow: false }))).id
  await request.dispose()
})

test.afterAll(async ({ playwright, baseURL }) => {
  const { STATE } = await import('./env')
  const request = await playwright.request.newContext({ baseURL, storageState: STATE })
  await removeTask(request, id)
  await request.dispose()
})

test('面包屑写出每一级，可以逐级返回', async ({ page }) => {
  await page.goto(`/tasks/${id}/logs`)
  await expect(steps(page)).toHaveText(['任务列表', title, '运行日志'])
  await expect(trail(page).locator('[aria-current=page]')).toHaveText('运行日志')

  await trail(page).getByRole('link', { name: title }).click()
  await expect(page).toHaveURL(new RegExp(`/tasks/${id}$`))
  await expect(steps(page)).toHaveText(['任务列表', title])

  // Typing another name does not change where the page is
  await page.goto(`/tasks/${id}/edit`)
  await page.getByLabel('任务名称').fill('改过的名称')
  await expect(steps(page)).toHaveText(['任务列表', title, '编辑任务'])

  await page.goto('/tasks/new')
  await expect(steps(page)).toHaveText(['任务列表', '创建任务'])
  await trail(page).getByRole('link', { name: '任务列表' }).click()
  await expect(page).toHaveURL(/\/tasks$/)
  await expect(trail(page)).toHaveCount(0)
})

test('下级页面都有面包屑', async ({ page }) => {
  for (const [path, up, at] of [['/delayed/new', '延时任务', '创建延时任务'], ['/logs/clear', '系统日志', '清理日志'], ['/nodes/edit?name=worker1', '节点管理', '编辑节点'], ['/users/new', '账号管理', '创建用户']] as const) {
    await page.goto(path)
    await expect(steps(page)).toHaveText([up, at])
  }
})

test('手机上的面包屑只留上一级', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto(`/tasks/${id}/logs`)
  await expect(steps(page).filter({ visible: true })).toHaveText([title])
  await fits(page)
  await trail(page).getByRole('link', { name: title }).click()
  await expect(steps(page).filter({ visible: true })).toHaveText(['任务列表'])
})

test('顶栏、面包屑和正文左右对齐，宽屏上不留大片空白', async ({ page }) => {
  await page.goto(`/tasks/${id}/logs`)
  await expect(steps(page)).toHaveText(['任务列表', title, '运行日志'])
  for (const [width, edge] of [[390, 16], [1100, 32], [1440, 32], [1904, 32], [2560, 360]] as const) {
    await page.setViewportSize({ width, height: 900 })
    const at = await page.evaluate(() => {
      const box = (selector: string) => [...document.querySelectorAll(selector)].map((x) => x.getBoundingClientRect()).find((x) => x.width)!
      const right = document.documentElement.clientWidth
      return [box('.brand').left, box('.trail a').left + 8, box('h1').left, right - box('header .right').right, right - box('main .split').right].map(Math.round)
    })
    expect(at, `${width}px`).toEqual(Array(5).fill(edge))
  }
})

test('详细页都有返回按钮，回到列表时保留筛选', async ({ page, request }) => {
  const back = page.locator('main').getByRole('link', { name: '返回', exact: true })
  const delayed = await call<{ id: string }>(request, 'post', 'delayed-tasks', { sourceApp: '测试', topic: '返回', contentKey: unique('B'), delaySeconds: 3000, delayTime: fromNow(3000), notifyUrl: `${TARGET}/ok`, contentType: 'application/json', body: '', bodyParams: [], workers: ['worker1'] })
  // Opened by its address, a page leads to the one above it
  for (const [path, up] of [[`/tasks/${id}`, '/tasks'], [`/tasks/${id}/logs`, `/tasks/${id}`], [`/tasks/${id}/edit`, `/tasks/${id}`], ['/tasks/new', '/tasks'], [`/delayed/${delayed.id}`, '/delayed'], ['/delayed/new', '/delayed'], ['/logs/clear', '/logs'], ['/nodes/edit?name=worker1', '/nodes'], ['/users/new', '/users']] as const) {
    await page.goto(path)
    await back.click()
    await expect(page, path).toHaveURL((url) => url.pathname === up)
  }
  await call(request, 'post', `delayed-tasks/${delayed.id}/void`, {})

  // Opened from a list, it leads back to the list as it was
  await page.goto(`/tasks?title=${encodeURIComponent(title)}`)
  const row = page.locator('tbody tr')
  await expect(row).toHaveCount(1)
  for (const name of [title, '日志']) {
    await row.getByRole('link', { name }).click()
    await expect(page.getByRole('heading', { level: 1 })).toContainText(title)
    await back.click()
    await expect(page).toHaveURL(/\/tasks\?title=/)
    await expect(page.getByLabel('任务名称')).toHaveValue(title)
  }

  // Step by step from the log, without going round in circles
  await row.getByRole('link', { name: title }).click()
  await page.getByRole('link', { name: '运行日志' }).click()
  await expect(page).toHaveURL(/\/logs$/)
  await back.click()
  await expect(page).toHaveURL(new RegExp(`/tasks/${id}$`))
  await back.click()
  await expect(page).toHaveURL(/\/tasks\?title=/)
})
