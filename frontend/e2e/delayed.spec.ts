import { call, dialog, expect, fromNow, test, toast, unique } from './fixtures'
import { TARGET } from './env'

test('延时任务：创建，到时间后回调', async ({ page, target }) => {
  target.calls.length = 0
  const key = unique('SO')
  await page.goto('/delayed/new')
  await page.getByRole('button', { name: '保存任务' }).click()
  await expect(page.getByText('请填写业务关键字')).toBeVisible()
  await page.getByLabel('来源').fill('测试')
  await page.getByLabel('主题').fill('支付提醒')
  await page.getByLabel('业务关键字').fill(key)
  await page.getByRole('button', { name: '2 小时' }).click()
  await expect(page.getByLabel('延迟相对时间（秒）')).toHaveValue('7200')
  await expect(page.locator('.sentence')).toHaveText('创建后等待 2 小时 执行')
  // The absolute time sets the relative one
  await page.getByLabel('延迟绝对时间').fill(fromNow(3600).replace(' ', 'T'))
  await page.getByLabel('延迟绝对时间').blur()
  await expect.poll(async () => Math.abs(Number(await page.getByLabel('延迟相对时间（秒）').inputValue()) - 3600)).toBeLessThan(15)
  await page.getByLabel('延迟相对时间（秒）').fill('3')
  await page.getByLabel('回调地址').fill('ftp://x')
  await page.getByLabel('回调参数').fill(`{"key":"${key}"}`)
  await page.getByRole('button', { name: '保存任务' }).click()
  await expect(page.getByLabel('回调地址')).toHaveAttribute('aria-invalid', 'true')
  await page.getByLabel('回调地址').fill(`${TARGET}/ok?delayed`)
  await page.getByRole('button', { name: '保存任务' }).click()
  await expect(toast(page, '延时任务已创建')).toBeVisible()
  await expect(page.getByRole('heading', { name: '回调成功' })).toBeVisible({ timeout: 25_000 })
  expect(target.calls.filter((x) => x.url === '/ok?delayed')).toMatchObject([{ method: 'POST', body: `{"key":"${key}"}` }])

  await page.goto('/delayed')
  await page.getByLabel('业务关键字').fill(key)
  const row = page.locator('tbody tr')
  await expect(row).toHaveCount(1)
  await expect(row).toContainText('已完成')
  await row.getByRole('button', { name: '重置' }).click()
  await dialog(page).getByRole('button', { name: '重置任务' }).click()
  await expect(toast(page, '已重置')).toBeVisible()
  await expect.poll(() => target.calls.filter((x) => x.url === '/ok?delayed').length, { timeout: 20_000 }).toBe(2)
})

test('延时任务：立即执行、失败、作废、重置', async ({ page, request, target }) => {
  target.ok = false
  const key = unique('SO')
  const { id } = await call<{ id: string }>(request, 'post', 'delayed-tasks', { sourceApp: '测试', topic: '超时取消', contentKey: key, delaySeconds: 1800, delayTime: fromNow(1800), notifyUrl: `${TARGET}/fail?${key}`, contentType: 'application/x-www-form-urlencoded', body: '', bodyParams: [{ key: 'order', value: '1' }], workers: ['worker1', 'worker2'] })
  await page.goto('/delayed')
  await expect(page.locator('.marks a').filter({ hasText: key.slice(-4) })).toBeVisible()
  await page.getByLabel('业务关键字').fill(key)
  const row = page.locator('tbody tr')
  await expect(row).toHaveCount(1)
  await expect(row).toContainText('已就绪')

  await row.getByRole('button', { name: '立即执行' }).click()
  await dialog(page).getByRole('button', { name: '立即执行' }).click()
  await expect(dialog(page).getByRole('alert')).toBeVisible()
  await dialog(page).getByRole('button', { name: '取消' }).click()
  expect(target.calls.find((x) => x.url === `/fail?${key}`)?.body).toBe('order=1')

  await row.getByRole('button', { name: '作废' }).click()
  await dialog(page).getByRole('button', { name: '作废任务' }).click()
  await expect(row).toContainText('已作废')
  await row.getByRole('button', { name: '重置' }).click()
  await dialog(page).getByRole('button', { name: '重置任务' }).click()
  await expect(row).toContainText('已就绪')

  target.ok = true
  await row.getByRole('link', { name: '日志' }).click()
  await page.getByRole('button', { name: '立即执行' }).click()
  await dialog(page).getByRole('button', { name: '立即执行' }).click()
  await expect(toast(page, '回调成功')).toBeVisible()
  await expect(page.getByRole('heading', { name: '回调成功' })).toBeVisible()
  await expect(page.locator('main ol').first()).toContainText('手动执行')
  target.ok = false
  expect(id).toBeTruthy()
})
