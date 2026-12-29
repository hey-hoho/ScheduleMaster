import { call, dialog, expect, removeTask, runResult, shoot, taskForm, test, toast, unique } from './fixtures'
import { TARGET, USER } from './env'

test('节点：改权重，其他信息只能看', async ({ page, request }) => {
  await page.goto('/nodes')
  const row = page.getByRole('row').filter({ hasText: 'worker2' })
  await expect(page.getByRole('row').filter({ hasText: '主节点' }).getByRole('link', { name: '编辑' })).toHaveCount(0)
  await row.getByRole('link', { name: '编辑' }).click()
  await expect(page.getByLabel('主机地址')).toHaveAttribute('readonly')
  await expect(page.getByLabel('主机 ID')).toHaveValue(/^[0-9a-z-]{8,64}$/i)
  const weight = page.getByRole('spinbutton', { name: '权重' })
  const before = await weight.inputValue()
  await weight.fill('2000')
  await page.getByRole('button', { name: '保存节点' }).click()
  await expect(page.getByText('请填写 0 到 1000 之间的整数')).toBeVisible()
  await weight.fill('77')
  await page.getByRole('button', { name: '保存节点' }).click()
  await expect(row).toContainText('77')
  await call(request, 'put', 'nodes/item?name=worker2', { priority: Number(before) })
})

test('节点列表显示主机 ID、在线时间和任务数', async ({ page, request }) => {
  type Node = { name: string; type: string; machineId: string; startTime: string; tasks: number }
  const tasksOf = async (name: string) => (await call<Node[]>(request, 'get', 'nodes')).find((x) => x.name === name)!
  const before = (await tasksOf('worker1')).tasks
  const { id } = await call<{ id: string }>(request, 'post', 'tasks', taskForm({ title: unique('算数'), url: `${TARGET}/ok`, workers: ['worker1'] }))
  try {
    const node = await tasksOf('worker1')
    expect(node.tasks).toBe(before + 1)
    await page.goto('/nodes')
    await expect(page.getByRole('columnheader', { name: '任务数' })).toBeVisible()
    const cell = async (row: string, column: string) => {
      const at = (await page.getByRole('columnheader').allTextContents()).indexOf(column)
      return page.getByRole('row').filter({ hasText: row }).locator('th, td').nth(at)
    }
    await expect(await cell('worker1', '任务数')).toHaveText(String(before + 1))
    await expect(await cell('worker1', '主机 ID')).toHaveText(node.machineId.slice(0, 12))
    for (const row of ['worker1', 'worker2', '主节点']) await expect(await cell(row, '在线时间')).toHaveText(/分钟|小时|天/)
    await expect(await cell('主节点', '任务数')).toHaveText('-')
    await expect(page.getByRole('columnheader', { name: '主机名' })).toHaveCount(0)
    await page.getByLabel('查找').fill(node.machineId)
    await expect(page.getByRole('row').filter({ hasText: 'worker1' })).toBeVisible()
  } finally { await removeTask(request, id) }
})

test('节点：运行中的不能删除，下线的可以', async ({ page, request }) => {
  await page.goto('/nodes')
  const row = page.getByRole('row').filter({ hasText: 'worker1' })
  await expect(row).toContainText('运行中')
  await expect(row.getByRole('button', { name: '删除' })).toHaveCount(0)
  await expect(call(request, 'delete', 'nodes/item?name=worker1')).rejects.toThrow('只能删除已下线的节点')
  // No worker is offline here, so show one
  await page.route('**/console-api/nodes', async (route) => {
    const response = await route.fetch()
    const body = await response.json()
    const gone = { ...body.data.find((x: { name: string }) => x.name === 'worker1'), name: 'gone-1', status: 0, enabled: true, busy: 0, startTime: null }
    await route.fulfill({ json: { ...body, data: [...body.data, gone] } })
  })
  await page.reload()
  const gone = page.getByRole('row').filter({ hasText: 'gone-1' })
  await expect(gone).toContainText('下线')
  await expect(gone.getByRole('button', { name: '休息' })).toBeVisible()
  await expect(page.getByText('节点会自动重新上线')).toBeVisible()
  await shoot(page, 'desktop/29-节点下线')
  await gone.getByRole('button', { name: '删除' }).click()
  await expect(dialog(page)).toContainText('再次启动时，会重新出现在列表里')
  await dialog(page).getByRole('button', { name: '取消' }).click()
  // The page asks for the list again and again, also while the test ends
  await page.unrouteAll({ behavior: 'ignoreErrors' })
})

test('节点：休息后不接收任务，启用后恢复', async ({ page }) => {
  await page.goto('/nodes')
  const row = page.getByRole('row').filter({ hasText: 'worker2' })
  await row.getByRole('button', { name: '休息' }).click()
  await dialog(page).getByRole('button', { name: '开始休息' }).click()
  await expect(row).toContainText('空闲', { timeout: 30_000 })
  await page.goto('/tasks/new')
  await expect(page.getByRole('checkbox', { name: /worker2/ })).not.toBeChecked()
  await expect(page.getByRole('checkbox', { name: /worker1/ })).toBeChecked()
  await page.goto('/nodes')
  await row.getByRole('button', { name: '启用' }).click()
  await expect(toast(page, 'worker2 已启用')).toBeVisible({ timeout: 20_000 })
  await expect(row).toContainText('运行中')
})

test('系统设置：修改、放弃、校验、保存', async ({ page, request }) => {
  const before = (await call<{ values: Record<string, string> }>(request, 'get', 'settings')).values
  await page.goto('/settings')
  const spans = page.getByLabel('回调失败重试间隔')
  await expect(page.getByRole('button', { name: '保存设置' })).toBeDisabled()
  await spans.fill('7')
  await expect(page.getByText('现在是 7、14、21 秒')).toBeVisible()
  await page.getByRole('button', { name: '放弃修改' }).click()
  await expect(spans).toHaveValue(before.DelayTask_RetrySpans!)
  await spans.fill('0')
  await page.getByRole('button', { name: '保存设置' }).last().click()
  await expect(page.locator('.error').filter({ hasText: '1 到' })).toBeVisible()
  await spans.fill('7')
  await page.getByText('绝对时间').click()
  await page.getByRole('button', { name: '保存设置' }).last().click()
  await expect(toast(page, '设置已保存')).toBeVisible()
  await page.reload()
  await expect(spans).toHaveValue('7')
  await expect(page.getByLabel('绝对时间')).toBeChecked()
  await page.goto('/delayed/new')
  await expect(page.getByText('系统当前按绝对时间执行')).toBeVisible()
  await call(request, 'put', 'settings', { DelayTask_RetrySpans: before.DelayTask_RetrySpans, DelayTask_DelayPattern: before.DelayTask_DelayPattern })
})

test('系统设置：发送测试邮件', async ({ page, target }) => {
  target.mails.length = 0
  await page.goto('/settings#email')
  await page.getByLabel('邮件服务器').fill('127.0.0.1')
  await page.getByLabel('端口').fill('9')
  await page.getByLabel('发件人账号').fill('alert@example.com')
  await page.getByLabel('发件人密码').fill('mail-pass')
  await page.getByLabel('测试发送').fill('ops@example.com')
  await page.getByRole('button', { name: '发送测试邮件' }).click()
  await expect(page.getByText('测试邮件没有发送成功')).toBeVisible({ timeout: 40_000 })
  await page.getByLabel('端口').fill(String(target.smtpPort))
  await page.getByRole('button', { name: '发送测试邮件' }).click()
  await expect(page.getByText('已发到 ops@example.com')).toBeVisible({ timeout: 40_000 })
  expect(target.mails).toHaveLength(1)
  expect(target.mails[0]).toContain('To: ')
  await page.getByRole('button', { name: '放弃修改' }).click()
})

test('系统日志：筛选、清理一个任务的日志', async ({ page, request }) => {
  const title = unique('写日志')
  const { id } = await call<{ id: string }>(request, 'post', 'tasks', taskForm({ title, url: `${TARGET}/broken` }))
  await call(request, 'post', `tasks/${id}/run`, {})
  await runResult(request, id)
  await page.goto('/logs')
  await page.getByLabel('任务').selectOption({ label: title })
  // The workers write their logs every few seconds
  await expect(async () => {
    await page.getByRole('button', { name: '刷新' }).click()
    await expect(page.locator('tbody tr').filter({ hasText: `${title}"运行失败` })).toHaveCount(1, { timeout: 1000 })
  }).toPass({ timeout: 15_000 })
  await page.getByRole('button', { name: '异常' }).click()
  await expect(page.locator('tbody tr')).toHaveCount(1)
  await page.getByText('查看堆栈').click()
  await expect(page.locator('tbody pre')).toBeVisible()
  await page.getByLabel('从').fill('2001-01-01')
  await page.getByLabel('到', { exact: true }).fill('2001-01-02')
  await expect(page.getByText('没有符合条件的日志')).toBeVisible()

  await page.getByRole('link', { name: '清理日志' }).click()
  // The list of logs has a field with the same name
  await expect(page).toHaveURL(/\/logs\/clear/)
  await page.getByLabel('任务').selectOption({ label: title })
  await page.getByRole('button', { name: '自定义' }).click()
  await page.getByRole('button', { name: '清理这些日志' }).click()
  await expect(page.getByText('请选择结束日期')).toBeVisible()
  await page.getByLabel('结束日期').fill(await page.evaluate(() => new Date(Date.now() - new Date().getTimezoneOffset() * 60000).toISOString().slice(0, 10)))
  await page.getByRole('button', { name: '清理这些日志' }).click()
  await expect(dialog(page)).toContainText(title)
  await dialog(page).getByRole('button', { name: '清理日志' }).click()
  await expect(toast(page, /已清理 \d+ 条日志/)).toBeVisible()
  expect((await call<{ total: number }>(request, 'get', `logs?taskId=${id}&page=1&size=10`)).total).toBe(0)
  await removeTask(request, id)
})

test('服务器连不上时说明原因，恢复后可以重试', async ({ page }) => {
  await page.route('**/console-api/tasks?*', (route) => route.abort())
  await page.goto('/tasks')
  await expect(page.getByText('没有连上服务器，请检查网络后重试。')).toBeVisible()
  await page.unroute('**/console-api/tasks?*')
  await page.getByRole('button', { name: '重新加载' }).click()
  await expect(page.getByText('没有连上服务器')).toHaveCount(0)
})

test('开放接口照常可用', async ({ request }) => {
  // The callers sign with a secret, so a call without one is refused by the API itself and not by the login page
  const response = await request.post('/api/task/start', { form: { id: '3f2504e0-4f89-11d3-9a0c-0305e82c3301' }, headers: { ms_auth_user: USER } })
  expect(response.headers()['content-type'] ?? '').not.toContain('text/html')
  expect((await request.get('/api/no-such-thing')).status()).toBe(404)
  expect((await request.get('/static/downloadpluginfile?pluginname=Hos.ScheduleMaster.Demo')).status()).toBe(200)
})
