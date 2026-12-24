import { markRaw, reactive, ref, shallowRef, type Component } from 'vue'
import { ApiError } from './http'

export type Kind = 'ok' | 'err' | 'warn' | 'info'

export interface Toast {
  id: number
  /** When it was shown */
  at: number
  kind: Kind | 'load'
  title: string
  text?: string
  /** A button on the toast, such as 撤销 or 重试 */
  action?: { label: string; run: () => void }
}

export const toasts = ref<Toast[]>([])
const timers = new Map<number, ReturnType<typeof setTimeout>>()
let count = 0

export function toast(kind: Toast['kind'], title: string, text?: string, action?: Toast['action']) {
  const item: Toast = { id: ++count, at: Date.now(), kind, title, text, action }
  toasts.value = [...toasts.value, item].slice(-4)
  arm(item)
  return item.id
}

/** Failures stay until they are closed; an undo stays longer than plain news */
export function arm(item: Toast) {
  hold(item)
  if (item.kind !== 'load' && item.kind !== 'err') timers.set(item.id, setTimeout(() => drop(item.id), item.action ? 8000 : 4000))
}

export const hold = (item: Toast) => clearTimeout(timers.get(item.id))

export function drop(id: number) {
  clearTimeout(timers.get(id))
  timers.delete(id)
  toasts.value = toasts.value.filter((x) => x.id !== id)
}

/** A failure belongs to the page it happened on. One that was reported on the way to the next page stays. */
export function leavePage() {
  for (const t of toasts.value) if (t.kind === 'err' && Date.now() - t.at > 1000) drop(t.id)
}

export const messageOf = (e: unknown) => (e instanceof ApiError ? e.message : '页面出现异常，请刷新后重试')

/** Show progress while something runs that takes a moment. Returns undefined when it failed, after saying so. */
export async function progress<T>(loading: string, work: () => Promise<T>, failed: string, retry?: () => void): Promise<{ value: T } | undefined> {
  const id = toast('load', loading)
  try {
    const value = await work()
    drop(id)
    return { value }
  } catch (e) {
    drop(id)
    report(e, failed, retry)
    return undefined
  }
}

export function report(e: unknown, failed: string, retry?: () => void) {
  if (!(e instanceof ApiError)) console.error(e)
  // The login page explains this one
  if (e instanceof ApiError && e.status === 401) return
  toast('err', failed, messageOf(e), retry && { label: '重试', run: retry })
}

export interface DialogOptions {
  kind?: Kind
  title: string
  text?: string
  list?: string[]
  pre?: string
  /** Longer content, which scrolls between the title and the buttons */
  body?: Component
  width?: string
  ok: string
  /** Label of the button while the work runs */
  doing?: string
  /** false hides the button */
  cancel?: string | false
  /** Warnings get a red button, unless what they do can be undone */
  red?: boolean
  /** The dialog stays open while this runs and shows why it failed */
  work?: () => Promise<unknown>
}

export interface DialogState extends DialogOptions { busy: boolean; error: string; close: (ok: boolean) => void }

export const dialog = shallowRef<DialogState | null>(null)

/** Ask and, when the answer is yes, do it. Resolves to whether it was done. */
export function ask(options: DialogOptions): Promise<boolean> {
  dialog.value?.close(false)
  return new Promise((resolve) => {
    const state: DialogState = reactive({
      ...options,
      body: options.body && markRaw(options.body),
      busy: false,
      error: '',
      close(ok: boolean) {
        if (dialog.value === state) dialog.value = null
        resolve(ok)
      },
    })
    dialog.value = state
  })
}

export async function accept(state: DialogState) {
  if (state.busy) return
  if (!state.work) return state.close(true)
  state.busy = true
  state.error = ''
  try {
    await state.work()
    state.close(true)
  } catch (e) {
    if (e instanceof ApiError && e.status === 401) return state.close(false)
    if (!(e instanceof ApiError)) console.error(e)
    state.error = messageOf(e)
  } finally {
    state.busy = false
  }
}

export async function copy(text: string, done: string) {
  try {
    await navigator.clipboard.writeText(text)
  } catch {
    // The clipboard needs https, but many intranets have only http
    const area = document.createElement('textarea')
    area.value = text
    area.style.position = 'fixed'
    // Inside an open dialog the focus must not leave it
    ;(document.getElementById('dialog') ?? document.body).append(area)
    area.select()
    const ok = document.execCommand('copy')
    area.remove()
    if (!ok) { toast('err', '没有复制成功', '请手动选中后复制'); return }
  }
  toast('ok', done)
}
