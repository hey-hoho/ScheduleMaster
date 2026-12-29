import { createServer, type IncomingMessage } from 'node:http'
import { createServer as createTcp, type Server as NetServer } from 'node:net'
import { test as base, expect, type APIRequestContext, type Page } from '@playwright/test'
import { SHOTS, STATE, TARGET_PORT } from './env'

export interface Call { method: string; url: string; body: string; headers: IncomingMessage['headers'] }

/** What the tasks call: /ok answers success, /fail a server error, /broken closes the connection, /slow takes its time */
export interface Target { calls: Call[]; ok: boolean; mails: string[]; smtpPort: number }

function smtp(mails: string[]) {
  // Just enough of a mail server to take a mail from an account
  return createTcp((socket) => {
    let data = ''
    let mode: 'command' | 'user' | 'password' | 'mail' = 'command'
    const say = (line: string) => socket.write(`${line}\r\n`)
    say('220 test')
    socket.on('error', () => {})
    socket.on('data', (chunk) => {
      data += chunk
      for (;;) {
        const end = mode === 'mail' ? data.indexOf('\r\n.\r\n') : data.indexOf('\r\n')
        if (end < 0) return
        const line = data.slice(0, end)
        data = data.slice(end + (mode === 'mail' ? 5 : 2))
        if (mode === 'mail') { mails.push(line); mode = 'command'; say('250 ok') }
        else if (mode === 'user') { mode = 'password'; say('334 UGFzc3dvcmQ6') }
        else if (mode === 'password') { mode = 'command'; say('235 ok') }
        else if (/^EHLO/i.test(line)) socket.write('250-test\r\n250 AUTH LOGIN PLAIN\r\n')
        else if (/^AUTH PLAIN/i.test(line)) say('235 ok')
        else if (/^AUTH LOGIN/i.test(line)) { mode = line.trim().split(' ').length > 2 ? 'password' : 'user'; say(mode === 'user' ? '334 VXNlcm5hbWU6' : '334 UGFzc3dvcmQ6') }
        else if (/^DATA/i.test(line)) { mode = 'mail'; say('354 go') }
        else if (/^QUIT/i.test(line)) { say('221 bye'); socket.end() }
        else say('250 ok')
      }
    })
  })
}

const listen = (server: NetServer, port: number) => new Promise<void>((done, fail) => {
  server.once('error', fail)
  server.listen(port, '127.0.0.1', done)
})

export const test = base.extend<{ errors: string[] }, { target: Target }>({
  storageState: STATE,
  target: [async ({}, use) => {
    const target: Target = { calls: [], ok: false, mails: [], smtpPort: TARGET_PORT + 1000 }
    const server = createServer((request, response) => {
      let body = ''
      request.on('data', (x) => { body += x })
      request.on('end', () => {
        target.calls.push({ method: request.method!, url: request.url!, body, headers: request.headers })
        if (request.url!.startsWith('/broken') && !target.ok) return void request.socket.destroy()
        const fail = request.url!.startsWith('/fail') && !target.ok
        setTimeout(() => response.writeHead(fail ? 500 : 200).end(fail ? 'error' : 'success'), request.url!.startsWith('/slow') ? 8000 : 0)
      })
    })
    const mail = smtp(target.mails)
    await listen(server, TARGET_PORT)
    await listen(mail, target.smtpPort)
    await use(target)
    server.closeAllConnections()
    server.close()
    mail.close()
  }, { scope: 'worker', auto: true }],
  // Any error in the page fails the test
  errors: [async ({ page }, use) => {
    const errors: string[] = []
    page.on('pageerror', (e) => errors.push(String(e)))
    page.on('console', (m) => { if ((m.type() === 'error' || m.type() === 'warning') && !/Failed to load resource/.test(m.text())) errors.push(m.text()) })
    await use(errors)
    expect(errors).toEqual([])
  }, { auto: true }],
})
export { expect }

/** A name that no other run uses */
export const unique = (name: string) => `${name}${Date.now().toString(36).slice(-5)}`

export async function call<T>(request: APIRequestContext, method: 'get' | 'post' | 'put' | 'delete', path: string, data?: unknown): Promise<T> {
  const response = await request[method](`/console-api/${path}`, { data })
  const result = await response.json()
  if (!result.success) throw new Error(`${method} ${path}: ${result.message} ${JSON.stringify(result.errors)}`)
  return result.data
}

export const taskForm = (form: object) => ({
  title: '', remark: '', metaType: 2, runLoop: true, cron: '0 0 0 1 1 ?', startDate: null, endDate: null, assemblyName: '', className: '', method: 'POST',
  url: '', contentType: 'application/json', headers: [], body: '', bodyParams: [], workers: ['worker1', 'worker2'], params: [], keepers: [], nexts: [], runNow: true, ...form,
})

export async function removeTask(request: APIRequestContext, id: string) {
  await request.post(`/console-api/tasks/${id}/stop`, { data: {} })
  await request.delete(`/console-api/tasks/${id}`)
}

/** Wait until a task has a finished run and return its result */
export async function runResult(request: APIRequestContext, id: string, count = 1) {
  let results: number[] = []
  await expect.poll(async () => {
    const page = await call<{ rows: { result: number; end: string | null }[] }>(request, 'get', `tasks/${id}/traces?page=1&size=20`)
    results = page.rows.filter((x) => x.end && x.result).map((x) => x.result)
    return results.length
  }, { timeout: 30_000 }).toBeGreaterThanOrEqual(count)
  return results[0]
}

export const toast = (page: Page, text: string | RegExp) => page.locator('.toast').filter({ hasText: text })
export const dialog = (page: Page) => page.locator('#dialog')

export async function shoot(page: Page, name: string) {
  await page.evaluate(() => document.fonts.ready)
  // The page scrolls below its header; let it grow, so that the picture shows all of it
  const style = await page.addStyleTag({ content: '.frame { height: auto !important; min-height: 100vh } #body { overflow: visible !important }' })
  await page.screenshot({ path: `${SHOTS}/${name}.png`, fullPage: true, animations: 'disabled' })
  await style.evaluate((x) => (x as Element).remove())
}

/** Nothing may stick out of the page sideways */
export async function fits(page: Page) {
  const found = await page.evaluate(() => [document.documentElement, document.getElementById('body')].filter((x) => !!x).map((x) => x.scrollWidth - x.clientWidth))
  expect(Math.max(...found), 'how far the content sticks out').toBeLessThanOrEqual(0)
}



/** The time some seconds from now, as the API takes it. The master runs on this machine. */
export const fromNow = (seconds: number) => new Date(Date.now() + seconds * 1000 - new Date().getTimezoneOffset() * 60_000).toISOString().slice(0, 19).replace('T', ' ')
