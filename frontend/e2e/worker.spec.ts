import { call, dialog, expect, fits, removeTask, shoot, taskForm, test, toast, unique } from './fixtures'
import { TARGET } from './env'
import type { APIRequestContext } from '@playwright/test'

/** The home page of a worker, which is served by the worker itself */
async function home(request: APIRequestContext, name: string) {
  const nodes = await call<{ name: string; protocol: string; host: string }[]>(request, 'get', 'nodes')
  const node = nodes.find((x) => x.name === name)!
  return `${node.protocol}://${node.host}/`
}

test('worker 主页：待命、在忙', async ({ page, request }) => {
  await page.goto(await home(request, 'worker1'))
  await expect(page).toHaveTitle('worker1 - ScheduleMaster')
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('worker1')
  await expect(page.getByRole('status')).toHaveText('待命，没有任务在运行。')
  await expect(page.locator('#version')).toHaveText(/^v\d+\.\d+\.\d+$/)
  const before = Number(await page.locator('#tasks').textContent())
  await shoot(page, 'desktop/24-worker主页-待命')

  const { id } = await call<{ id: string }>(request, 'post', 'tasks', taskForm({ title: unique('慢任务'), url: `${TARGET}/slow`, workers: ['worker1'] }))
  try {
    await call(request, 'post', `tasks/${id}/run`, {})
    await expect(page.getByRole('status')).toHaveText('在忙，正在运行 1 个任务。')
    await expect(page.locator('#said')).toBeVisible()
    await expect(page.locator('#tasks')).toHaveText(String(before + 1))
    await shoot(page, 'desktop/25-worker主页-在忙')
    await page.setViewportSize({ width: 390, height: 844 })
    await fits(page)
    await shoot(page, 'mobile/25-worker主页-在忙')
    await expect(page.getByRole('status')).toHaveText('待命，没有任务在运行。', { timeout: 20_000 })
  } finally { await removeTask(request, id) }
})

test('worker 主页：休息、停止', async ({ page, request, context }) => {
  const worker = await context.newPage()
  await worker.goto(await home(request, 'worker2'))
  await page.goto('/nodes')
  const row = page.getByRole('row').filter({ hasText: 'worker2' })
  await row.getByRole('button', { name: '休息' }).click()
  await dialog(page).getByRole('button', { name: '开始休息' }).click()
  await expect(worker.getByRole('status')).toHaveText(/^空闲，不接收任务/)
  await shoot(worker, 'desktop/26-worker主页-空闲')
  await row.getByRole('button', { name: '启用' }).click()
  await expect(toast(page, 'worker2 已启用')).toBeVisible({ timeout: 20_000 })
  await expect(worker.getByRole('status')).toHaveText('待命，没有任务在运行。')

  // The program stops answering, then comes back
  await worker.route('**/api/server/status', (route) => route.abort())
  await expect(worker.getByRole('status')).toHaveText(/^连不上这个程序/)
  await expect(worker.locator('#running')).toHaveText('-')
  await shoot(worker, 'desktop/27-worker主页-连不上')
  await worker.unroute('**/api/server/status')
  await expect(worker.getByRole('status')).toHaveText('待命，没有任务在运行。')
})

test('worker 主页：正在加入、连不上数据库、正在退出', async ({ page, request }) => {
  let state = 'joining'
  await page.route('**/api/server/status', (route) => route.fulfill({ json: { name: 'worker1', state, running: 0, tasks: 0, delayed: 0, startTime: '2026-01-01 08:00:00', now: '2026-01-02 11:30:00', version: '3.0.0' } }))
  await page.goto(await home(request, 'worker1'))
  await expect(page.getByRole('status')).toHaveText(/^正在加入/)
  await expect(page.locator('#uptime')).toHaveText('1 天 3 小时')
  await expect(page.locator('#clock')).toHaveText('11:30')
  state = 'fenced'
  await expect(page.getByRole('status')).toHaveText(/^连不上数据库/)
  await shoot(page, 'desktop/28-worker主页-连不上数据库')
  state = 'stopping'
  await expect(page.getByRole('status')).toHaveText(/^正在退出/)
})

test('worker 主页不需要登录，其他接口仍然需要密钥', async ({ request }) => {
  const base = await home(request, 'worker1')
  const status = await (await request.get(`${base}api/server/status`)).json()
  expect(Object.keys(status).sort()).toEqual(['delayed', 'name', 'now', 'running', 'startTime', 'state', 'tasks', 'version'])
  expect((await request.get(`${base}health/ready`)).status()).toBe(200)
  expect((await request.post(`${base}api/server/sync`)).status()).toBe(401)
})
