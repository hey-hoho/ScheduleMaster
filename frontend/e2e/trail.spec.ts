import type { Page } from '@playwright/test'
import { call, expect, fits, removeTask, taskForm, test, unique } from './fixtures'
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
