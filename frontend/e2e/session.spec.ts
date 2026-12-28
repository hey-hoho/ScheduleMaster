import { call, dialog, expect, fits, shoot, test, toast, unique } from './fixtures'
import { INITIAL_PASSWORD, PASSWORD, USER } from './env'

test.describe('没有登录时', () => {
  test.use({ storageState: { cookies: [], origins: [] } })

  test('先登录，再回到想打开的页面', async ({ page }) => {
    await page.goto('/tasks?tab=paused')
    await expect(page).toHaveURL(/\/login\?from=/)
    await page.getByRole('button', { name: '登录' }).click()
    await expect(page.getByText('请填写用户名')).toBeVisible()
    await expect(page.getByLabel('用户名')).toBeFocused()

    await page.getByLabel('用户名').fill(USER)
    await page.getByLabel('密码').fill('not-the-password')
    await page.getByRole('button', { name: '登录' }).click()
    await expect(page.getByText('登录没有成功')).toBeVisible()
    await expect(page.getByLabel('密码')).toHaveValue('')

    await page.getByLabel('密码').fill(PASSWORD)
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(/\/tasks\?tab=paused$/)

    await page.getByLabel('admin 的账号菜单').click()
    await page.getByRole('button', { name: '退出账号' }).click()
    await expect(page).toHaveURL(/\/login$/)
    await page.goto('/tasks')
    await expect(page).toHaveURL(/\/login/)
  })

  test('螃蟹在刻度尺上来回爬，系统设置了减少动画时停住', async ({ page }) => {
    await page.goto('/login')
    const crab = page.locator('.walker')
    // Jump to moments of the walk instead of waiting for them
    const at = async (ms: number) => {
      await page.evaluate((t) => document.getAnimations().forEach((a) => { a.pause(); a.currentTime = t }), ms)
      return (await crab.boundingBox())!
    }
    const beach = (await page.locator('.beach').boundingBox())!
    const [start, middle, end, back] = [await at(0), await at(4500), await at(9000), await at(18_000)]
    expect(start.x).toBeCloseTo(beach.x + 12, 0)
    expect(middle.x).toBeGreaterThan(start.x + 50)
    expect(end.x + end.width).toBeCloseTo(beach.x + beach.width - 12, 0)
    expect(back.x).toBeCloseTo(start.x, 0)

    await page.emulateMedia({ reducedMotion: 'reduce' })
    expect(await page.evaluate(() => document.getAnimations().length)).toBe(0)
  })

  test('螃蟹不时吐出气泡框，里面是任务名称', async ({ page }) => {
    await page.goto('/login')
    const said = page.locator('.said')
    await expect(said).toHaveText(/^[一-龥]{4,8}$/)
    const first = await said.textContent()
    // On the whole way the box stays on the beach
    const outside = await page.evaluate(() => [0, 2000, 4500, 7000, 9000].filter((t) => {
      for (const a of document.getAnimations()) if (['walk', 'lean'].includes((a as CSSAnimation).animationName)) a.currentTime = t
      const [box, beach] = ['.said', '.beach'].map((x) => document.querySelector(x)!.getBoundingClientRect())
      return box!.left < beach!.left || box!.right > beach!.right
    }))
    expect(outside).toEqual([])
    await expect(said).toHaveCount(0)
    await expect(said).toBeVisible()
    expect(await said.textContent()).not.toBe(first)

    // It stands still for a second while it says something, then walks on
    await expect(said).toHaveCount(0)
    const [appeared, soon, later] = await page.evaluate(async () => {
      const x = () => document.querySelector('.walker')!.getBoundingClientRect().x
      const wait = (ms: number) => new Promise((r) => setTimeout(r, ms))
      while (!document.querySelector('.said')) await wait(10)
      for (const a of document.getAnimations()) if (['walk', 'lean', 'pass'].some((n) => (a as CSSAnimation).animationName.startsWith(n))) a.currentTime = 3000
      const places = [x()]
      await wait(700)
      places.push(x())
      await wait(1100)
      return [...places, x()]
    })
    expect(soon).toBe(appeared)
    expect(later!).toBeGreaterThan(soon! + 10)

    await page.emulateMedia({ reducedMotion: 'reduce' })
    await expect(said).toBeHidden()
  })

  test('登录后不会跳到别的网站', async ({ page }) => {
    await page.goto('/login?from=//example.com/')
    await page.getByLabel('用户名').fill(USER)
    await page.getByLabel('密码').fill(PASSWORD)
    await page.getByRole('button', { name: '登录' }).click()
    await expect(page.getByRole('heading', { level: 1 })).toContainText('今天已运行')
    expect(new URL(page.url()).pathname).toBe('/')
  })

  test('接口只回答登录的人', async ({ request }) => {
    for (const path of ['dashboard', 'tasks', 'users', 'settings', 'logs', 'nodes', 'delayed-tasks']) expect((await request.get(`/console-api/${path}`)).status(), path).toBe(401)
  })
})

test('登录失效后，重新登录回到原来的页面', async ({ page, context }) => {
  await page.goto('/nodes')
  await expect(page.getByRole('heading', { name: '全部节点' })).toBeVisible()
  await context.clearCookies()
  await page.getByRole('link', { name: '系统设置' }).click()
  await expect(page.getByText('登录已失效', { exact: true })).toBeVisible()
  await page.getByLabel('用户名').fill(USER)
  await page.getByLabel('密码').fill(PASSWORD)
  await page.getByRole('button', { name: '登录' }).click()
  await expect(page).toHaveURL(/\/settings$/)
})

test('旧地址转到新页面', async ({ page }) => {
  const id = '3f2504e0-4f89-11d3-9a0c-0305e82c3301'
  for (const [from, to] of [
    ['/console/index', '/'], ['/schedule/index', '/tasks'], ['/schedule/create', '/tasks/new'], [`/schedule/detail?sid=${id}`, `/tasks/${id}`], [`/schedule/edit?id=${id}`, `/tasks/${id}/edit`],
    ['/delayedtask/index', '/delayed'], ['/system/node', '/nodes'], ['/system/log', '/logs'], ['/system/clearlog', '/logs/clear'], ['/system/config', '/settings'], ['/account/index', '/users'], ['/login/index', '/'],
  ] as const) {
    await page.goto(from)
    await expect(page.locator('main')).toBeVisible()
    expect(new URL(page.url()).pathname, from).toBe(to)
  }
})

test('用户：创建、修改、禁用、启用、重置密码、删除', async ({ page, browser, baseURL }) => {
  const name = unique('u')
  const row = page.getByRole('row').filter({ hasText: name })
  const signIn = async (password: string) => {
    const context = await browser.newContext({ baseURL, storageState: { cookies: [], origins: [] } })
    const guest = await context.newPage()
    await guest.goto('/login')
    await guest.getByLabel('用户名').fill(name)
    await guest.getByLabel('密码').fill(password)
    await guest.getByRole('button', { name: '登录' }).click()
    return { guest, context }
  }

  await page.goto('/users')
  await page.getByRole('link', { name: '创建用户' }).click()
  await page.getByRole('button', { name: '保存用户' }).click()
  await expect(page.getByText('请填写姓名')).toBeVisible()
  await page.getByLabel('用户名').fill(USER)
  await page.getByLabel('密码').fill('first-pass')
  await page.getByLabel('姓名').fill('测试用户')
  await page.getByLabel('邮箱').fill('not-an-address')
  await page.getByRole('button', { name: '保存用户' }).click()
  await expect(page.locator('.error').filter({ hasText: /./ }).first()).toBeVisible()
  await page.getByLabel('用户名').fill(name)
  await page.getByLabel('邮箱').fill(`${name}@example.com`)
  await page.getByRole('button', { name: '保存用户' }).click()
  await expect(toast(page, '已保存')).toBeVisible()
  await expect(row).toContainText('有效')

  await row.getByRole('link', { name: '编辑' }).click()
  await expect(page.getByLabel('用户名')).toHaveAttribute('readonly', '')
  await page.getByLabel('姓名').fill('改过的名字')
  await page.getByRole('button', { name: '保存用户' }).click()
  await expect(row).toContainText('改过的名字')

  await page.getByLabel('查找').fill('no-such-user')
  await expect(page.getByText('没有符合条件的用户')).toBeVisible()
  await page.getByRole('button', { name: '清空筛选条件' }).click()

  await row.getByRole('button', { name: '禁用' }).click()
  await dialog(page).getByRole('button', { name: '禁用用户' }).click()
  await expect(row).toContainText('已锁定')
  let other = await signIn('first-pass')
  await expect(other.guest.getByText('登录没有成功')).toBeVisible()
  await other.context.close()

  await row.getByRole('button', { name: '启用' }).click()
  await expect(row).toContainText('有效')

  // The user changes the password, which ends the session
  other = await signIn('first-pass')
  await other.guest.getByLabel(`${name} 的账号菜单`).click()
  await other.guest.getByRole('link', { name: '修改密码' }).click()
  await other.guest.getByLabel('当前密码').fill('wrong')
  await other.guest.getByLabel('新密码', { exact: true }).fill('second-pass')
  await other.guest.getByLabel('再输入一次新密码').fill('second-pas')
  await other.guest.getByRole('button', { name: '保存新密码' }).click()
  await expect(other.guest.getByText('两次输入的新密码不一致')).toBeVisible()
  await other.guest.getByLabel('再输入一次新密码').fill('second-pass')
  await other.guest.getByRole('button', { name: '保存新密码' }).click()
  await expect(other.guest.getByLabel('当前密码')).toHaveAttribute('aria-invalid', 'true')
  await other.guest.getByLabel('当前密码').fill('first-pass')
  await other.guest.getByRole('button', { name: '保存新密码' }).click()
  await dialog(other.guest).getByRole('button', { name: '去登录' }).click()
  await other.guest.getByLabel('用户名').fill(name)
  await other.guest.getByLabel('密码').fill('second-pass')
  await other.guest.getByRole('button', { name: '登录' }).click()
  await expect(other.guest.getByRole('heading', { level: 1 })).toContainText('今天已运行')
  await other.context.close()

  await row.getByRole('button', { name: '重置密码' }).click()
  await dialog(page).getByRole('button', { name: '重置密码' }).click()
  await expect(toast(page, '密码已重置')).toBeVisible()
  other = await signIn('second-pass')
  await expect(other.guest.getByText('登录没有成功')).toBeVisible()
  await other.context.close()

  // With the initial password, nothing works until it is changed
  other = await signIn(INITIAL_PASSWORD)
  const { guest } = other
  await expect(guest).toHaveURL(/\/password$/)
  await expect(guest.getByText('请先修改初始密码')).toBeVisible()
  await expect(guest.getByRole('navigation')).toHaveCount(0)
  await expect(guest.getByLabel('当前密码')).toBeVisible()
  await shoot(guest, 'desktop/修改初始密码')
  await guest.setViewportSize({ width: 390, height: 844 })
  await fits(guest)
  await shoot(guest, 'mobile/修改初始密码')
  await guest.goto('/tasks')
  await expect(guest).toHaveURL(/\/password$/)
  for (const path of ['dashboard', 'tasks', 'users', 'settings']) expect((await other.context.request.get(`/console-api/${path}`)).status(), path).toBe(403)
  await guest.getByLabel('当前密码').fill(INITIAL_PASSWORD)
  await guest.getByLabel('新密码', { exact: true }).fill('third-pass')
  await guest.getByLabel('再输入一次新密码').fill('third-pass')
  await guest.getByRole('button', { name: '保存新密码' }).click()
  await dialog(guest).getByRole('button', { name: '去登录' }).click()
  await guest.getByLabel('用户名').fill(name)
  await guest.getByLabel('密码').fill('third-pass')
  await guest.getByRole('button', { name: '登录' }).click()
  await expect(guest.getByRole('heading', { level: 1 })).toContainText('今天已运行')
  await expect(guest.getByRole('navigation')).toBeVisible()
  await other.context.close()

  await row.getByRole('button', { name: '删除' }).click()
  await dialog(page).getByRole('button', { name: '取消' }).click()
  await expect(row).toBeVisible()
  await row.getByRole('button', { name: '删除' }).click()
  await dialog(page).getByRole('button', { name: '删除用户' }).click()
  await expect(row).toHaveCount(0)
})

test('不能禁用或删除自己', async ({ page, request }) => {
  const me = await call<{ id: number }>(request, 'get', 'session')
  await page.goto('/users')
  const row = page.getByRole('row').filter({ has: page.getByRole('link', { name: '修改密码' }) })
  await expect(row.getByRole('button')).toHaveCount(0)
  expect((await (await request.delete(`/console-api/users/${me.id}`)).json()).success).toBe(false)
})
