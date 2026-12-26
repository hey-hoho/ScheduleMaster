import { call, expect, fits, removeTask, shoot, taskForm, test, unique } from './fixtures'
import { TARGET } from './env'

test('错过的运行：运行日志、仪表盘', async ({ page, request }) => {
  // The task is due every second and each run takes 8, so it falls behind until a run could not start in time.
  // That takes a bit more than NodeSetting:MaxLateSeconds, 60 by default.
  test.setTimeout(180_000)
  const title = unique('每秒的慢任务')
  const { id } = await call<{ id: string }>(request, 'post', 'tasks', taskForm({ title, cron: '* * * * * ?', url: `${TARGET}/slow`, workers: ['worker1'] }))
  try {
    await expect.poll(async () => (await call<{ total: number }>(request, 'get', `tasks/${id}/traces?result=4`)).total, { timeout: 150_000, intervals: [1000] }).toBeGreaterThan(0)

    await page.goto('/')
    await expect(page.getByText(/错过了运行$/).first()).toBeVisible()
    await shoot(page, 'desktop/29-仪表盘-错过的运行')

    await page.goto(`/tasks/${id}/logs`)
    await page.getByLabel('运行结果').selectOption('错过')
    const row = page.locator('.runs tbody tr').first()
    await expect(row).toContainText('错过')
    await expect(row).toContainText('定时')
    await row.getByRole('button').click()
    const detail = page.getByLabel('运行详情')
    await expect(detail.getByRole('heading')).toContainText('错过了运行')
    // The worker writes its logs every few seconds
    await expect(detail).toContainText(/计划在.*被错过：上一次运行从/, { timeout: 20_000 })
    await shoot(page, 'desktop/30-运行日志-错过')
    await page.setViewportSize({ width: 390, height: 844 })
    await fits(page)
    await shoot(page, 'mobile/30-运行日志-错过')
  } finally { await removeTask(request, id) }
})
