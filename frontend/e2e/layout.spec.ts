import type { Page } from '@playwright/test'
import { call, dialog, expect, fits, fromNow, removeTask, runResult, shoot, taskForm, test, unique } from './fixtures'
import { TARGET } from './env'

async function openInfo(page: Page, name: string) {
  await page.getByLabel(/的账号菜单$/).click()
  await page.getByRole('button', { name }).click()
}

test('关于产品和新变化是弹窗，不离开当前页面', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 620 })
  await page.goto('/tasks/new')
  await page.getByLabel('任务名称').fill('还没有保存')
  await openInfo(page, '关于产品')
  await expect(dialog(page)).toContainText('Apache License 2.0')
  await expect(dialog(page)).toContainText(/版本 \d+\.\d+\.\d+/)
  await expect(dialog(page).getByRole('list', { name: '核心特性' }).getByRole('listitem')).toHaveCount(4)
  await expect(dialog(page).getByRole('link', { name: 'HOHO' })).toBeVisible()
  await expect(dialog(page).getByRole('link', { name: 'ao.he@foxmail.com' })).toHaveAttribute('href', 'mailto:ao.he@foxmail.com')
  await expect(dialog(page).getByText(`版权所有 © 2019-${new Date().getFullYear()} HOHO`, { exact: true })).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(dialog(page)).toHaveCount(0)
  await expect(page.getByLabel(/的账号菜单$/)).toBeFocused()

  await openInfo(page, '新变化')
  await expect(dialog(page)).toContainText('升级到 3.0.0 之前')
  // The content scrolls between the title and the button, which stay in view
  const body = dialog(page).locator('.body')
  expect(await body.evaluate((x) => x.scrollHeight > x.clientHeight)).toBe(true)
  await body.evaluate((x) => { x.scrollTop = x.scrollHeight })
  await expect(dialog(page).getByRole('heading', { name: '新变化' })).toBeInViewport()
  await expect(dialog(page).getByText('优化运行统计')).toBeInViewport()
  const close = dialog(page).getByRole('button', { name: '关闭' }).last()
  await expect(close).toBeInViewport({ ratio: 1 })
  // Tab stays inside the dialog
  for (let i = 0; i < 6; i++) await page.keyboard.press('Tab')
  expect(await dialog(page).evaluate((x) => x.contains(document.activeElement))).toBe(true)
  await close.click()
  await expect(dialog(page)).toHaveCount(0)
  await expect(page).toHaveURL(/\/tasks\/new$/)
  await expect(page.getByLabel('任务名称')).toHaveValue('还没有保存')
})

test('顶部菜单固定，只有下面的正文滚动，返回时回到原来的位置', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 500 })
  await page.goto('/settings')
  await expect(page.getByLabel('发送测试邮件').or(page.getByRole('button', { name: '发送测试邮件' }))).toBeAttached()
  const header = page.locator('header')
  const body = page.locator('#body')
  const top = () => body.evaluate((x) => x.scrollTop)
  const [bar, area] = [(await header.boundingBox())!, (await body.boundingBox())!]
  expect([bar.y, area.y, area.y + area.height]).toEqual([0, bar.height, 500])
  expect(await page.evaluate(() => document.documentElement.scrollHeight - document.documentElement.clientHeight)).toBe(0)

  // The keys work at once, without a click into the page
  await page.keyboard.press('End')
  await expect.poll(top).toBeGreaterThan(200)
  await expect(page.getByRole('button', { name: '发送测试邮件' })).toBeInViewport()
  await expect(header).toBeInViewport({ ratio: 1 })
  expect(await page.evaluate(() => scrollY)).toBe(0)

  await page.getByRole('navigation', { name: '设置分组' }).getByRole('link', { name: 'HTTP 任务' }).click()
  await expect.poll(() => page.locator('#http').evaluate((x) => Math.round(x.getBoundingClientRect().top - document.getElementById('body')!.getBoundingClientRect().top))).toBe(16)

  const before = await top()
  await header.getByRole('link', { name: '账号管理' }).click()
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('账号管理')
  expect(await top()).toBe(0)
  await page.goBack()
  await expect.poll(async () => Math.abs((await top()) - before)).toBeLessThan(2)
  // A link to a group works too, although the settings come later than the page
  await page.goto('/dashboard')
  await page.goto('/settings#http')
  await expect(page.getByRole('heading', { name: 'HTTP 任务' })).toBeInViewport()
  await expect.poll(top).toBeGreaterThan(0)
})

test('账号菜单：显示当前账号，点别处或按 Esc 会收起', async ({ page }) => {
  await page.goto('/tasks')
  const button = page.getByLabel(/的账号菜单$/)
  const menu = page.locator('header .menu')
  await button.click()
  await expect(menu).toContainText('admin')
  // Not a place that takes the focus
  await page.getByRole('heading', { level: 1 }).click()
  await expect(menu).toBeHidden()

  await button.click()
  await page.keyboard.press('Tab')
  await expect(menu.getByRole('link', { name: '修改密码' })).toBeFocused()
  await page.keyboard.press('Escape')
  await expect(menu).toBeHidden()
  await expect(button).toBeFocused()

  await page.setViewportSize({ width: 390, height: 844 })
  await button.click()
  await expect(menu.getByRole('button', { name: '退出账号' })).toBeInViewport({ ratio: 1 })
  await fits(page)
  await menu.getByRole('link', { name: '修改密码' }).click()
  await expect(page).toHaveURL(/\/password$/)
  await expect(menu).toBeHidden()
})

test('运行日志：页数很多时分页条排列整齐，耗时图没有多余的滚动条', async ({ page, request }) => {
  const { id } = await call<{ id: string }>(request, 'post', 'tasks', taskForm({ title: unique('很多记录'), url: `${TARGET}/ok`, runNow: false }))
  let total = 462
  await page.route(/\/traces\?/, (route) => {
    const size = Number(new URL(route.request().url()).searchParams.get('size'))
    const rows = Array.from({ length: size }, (_, i) => ({ id: `run-${i}`, node: 'worker1', start: fromNow(-15 * i - 60), end: fromNow(-15 * i - 59), seconds: 0.2 + (i % 7) / 10, result: i % 5 === 2 ? 2 : 1, triggerType: 1, triggerId: null, triggerName: null }))
    return route.fulfill({ json: { success: true, data: { total, more: false, rows } } })
  })
  await page.route(/\/traces\/run-\d+\/logs/, (route) => route.fulfill({ json: { success: true, data: [] } }))
  const pager = page.getByRole('navigation', { name: '分页' })
  for (total of [462, 123_456]) {
    for (const width of [1904, 1440, 1280, 1000, 768, 390]) {
      await page.setViewportSize({ width, height: 900 })
      await page.goto(`/tasks/${id}/logs?page=20`)
      await expect(page.getByRole('heading', { level: 1 })).toContainText('很多记录')
      await expect(pager).toContainText(`共 ${total.toLocaleString('en-US')} 条`)
      await page.evaluate(() => document.fonts.ready)
      const at = `${total} 条，${width}px`
      const found = await pager.evaluate((nav) => {
        const box = nav.getBoundingClientRect()
        const parts = [...nav.querySelectorAll('span, label, button')].map((x) => x.getBoundingClientRect()).filter((x) => x.width)
        const middles = parts.map((x) => x.top + x.height / 2).sort((a, b) => a - b)
        return {
          rows: middles.filter((y, i) => !i || y - middles[i - 1]! > 12).length,
          left: Math.round(Math.min(...parts.map((x) => x.left)) - box.left),
          right: Math.round(box.right - Math.max(...parts.map((x) => x.right))),
        }
      })
      expect(found.rows, `${at}：行数`).toBe(1)
      expect(await pager.evaluate((x) => x.scrollWidth - x.clientWidth), `${at}：放得下`).toBeLessThanOrEqual(0)
      expect([found.left, found.right], `${at}：左右边缘`).toEqual([0, 0])
      const chart = page.locator('.scroll').filter({ has: page.locator('.chart') })
      expect(await chart.evaluate((x) => x.scrollHeight - x.clientHeight), `${at}：耗时图`).toBeLessThanOrEqual(0)
      await fits(page)
      if (total === 462 && [1904, 1440, 390].includes(width)) await shoot(page, `${{ 1904: 'wide', 1440: 'desktop', 390: 'mobile' }[width as 390]}/28-运行日志-很多记录`)
    }
  }
  await expect(pager.getByText(/^20 \/ /)).toBeVisible()
  // The bar follows the width of the window, and its buttons work in every form
  await page.setViewportSize({ width: 1904, height: 900 })
  await expect(pager.getByRole('button', { name: '第 21 页' })).toBeVisible()
  await expect(pager).toContainText('第 191 到 200 条')
  await page.setViewportSize({ width: 390, height: 900 })
  await pager.getByRole('button', { name: '下一页' }).click()
  await expect(page).toHaveURL(/page=21/)
  await expect(pager.getByText(/^21 \/ /)).toBeVisible()
  await removeTask(request, id)
})

test('运行日志：默认选中第一条，成功和失败用不同颜色', async ({ page, request, target }) => {
  target.ok = false
  const add = async (url: string) => (await call<{ id: string }>(request, 'post', 'tasks', taskForm({ title: unique('默认选中'), url: `${TARGET}${url}` }))).id
  const [good, bad] = [await add('/ok'), await add('/fail')]
  for (const id of [good, bad]) for (const count of [1, 2]) { await call(request, 'post', `tasks/${id}/run`, {}); await runResult(request, id, count) }

  const rows = page.locator('.runs tbody tr')
  const detail = page.getByRole('region', { name: '运行详情' })
  // Also when the address names a run that is gone
  for (const query of ['', '?run=00000000-0000-0000-0000-000000000000']) {
    await page.goto(`/tasks/${good}/logs${query}`)
    await expect(rows).toHaveCount(2)
    await expect(rows.first()).toHaveClass(/picked/)
    await expect(detail).toContainText('这次跑成功了')
    await expect(detail.locator('li')).not.toHaveCount(1)
  }
  await rows.nth(1).click()
  await expect(rows.nth(1)).toHaveClass(/picked/)
  // A filter without runs, and back
  await page.getByLabel('运行结果').selectOption('2')
  await expect(page.getByText('没有运行记录')).toBeVisible()
  await expect(detail).toHaveCount(0)
  await page.getByLabel('运行结果').selectOption('1')
  await expect(rows.first()).toHaveClass(/picked/)
  await expect(detail).toBeVisible()

  const colour = (selector: string, property: string) => page.locator(selector).first().evaluate((x, p) => getComputedStyle(x).getPropertyValue(p), property)
  expect(await colour('.chart i', 'background-color')).toBe('rgb(99, 189, 155)')
  expect(await colour('.runs .status', 'color')).toBe('rgb(28, 117, 86)')
  await expect(page.locator('.chart button').first()).toHaveAttribute('aria-label', /，成功，/)
  await expect(page.locator('.legend')).toContainText('成功')
  await expect(page.locator('.legend')).not.toContainText('失败')

  await page.goto(`/tasks/${good}`)
  await expect(page.locator('.rows .good')).toHaveText('成功')
  await page.goto(`/tasks/${bad}`)
  await expect(page.locator('.rows .bad')).toHaveText('失败')
  await page.goto(`/tasks/${bad}/logs`)
  await expect(detail).toContainText('这次没有跑成功')
  expect(await colour('.chart i', 'background-color')).toBe('rgb(222, 106, 91)')
  // The crab lies on its back and has lost its colour
  expect(await colour('.detail img', 'filter')).toBe('grayscale(1)')
  expect(await colour('.detail img', 'transform')).toMatch(/^matrix\(-1, /)
  await shoot(page, 'desktop/30-运行日志-失败的运行')
  expect(await colour('.runs .status', 'color')).toBe('rgb(191, 63, 48)')
  for (const id of [good, bad]) await removeTask(request, id)
})

test('运行日志：请求超时说明原因，并指向系统设置', async ({ page, request }) => {
  const headers = [{ key: 'sm-timeout', value: '1', remark: '' }]
  const { id } = await call<{ id: string }>(request, 'post', 'tasks', taskForm({ title: unique('请求超时'), url: `${TARGET}/slow`, headers }))
  await call(request, 'post', `tasks/${id}/run`, {})
  expect(await runResult(request, id)).toBe(2)

  await page.goto(`/tasks/${id}/logs`)
  const detail = page.getByRole('region', { name: '运行详情' })
  await expect(detail).toContainText('对方接口在规定时间内没有响应')
  await expect(detail).toContainText('请求超过1秒没有响应')
  await shoot(page, 'desktop/31-运行日志-请求超时')
  await detail.getByRole('link', { name: '系统设置' }).click()
  await expect(page).toHaveURL(/\/settings#http$/)
  await removeTask(request, id)
})
