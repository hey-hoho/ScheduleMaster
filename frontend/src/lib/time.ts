import { readonly, ref } from 'vue'

/**
 * The server sends its local time without a zone, and that is the time people mean when they plan a task.
 * Times are therefore kept as if they were UTC, so the zone and the clock of the browser never matter.
 */
export type Time = number

export const SECOND = 1000
export const MINUTE = 60 * SECOND
export const HOUR = 60 * MINUTE
export const DAY = 24 * HOUR

export function parse(text: string | null | undefined): Time | null {
  const m = /^(\d{4})-(\d\d)-(\d\d)(?:[ T](\d\d):(\d\d)(?::(\d\d))?)?$/.exec(text?.trim() ?? '')
  if (!m) return null
  const [y, mo, d, h, mi, s] = m.slice(1).map((x) => Number(x ?? 0)) as [number, number, number, number, number, number]
  const time = Date.UTC(y, mo - 1, d, h, mi, s)
  return new Date(time).getUTCDate() === d ? time : null
}

const pad = (n: number) => String(n).padStart(2, '0')

export function parts(t: Time) {
  const d = new Date(t)
  return {
    year: d.getUTCFullYear(),
    month: d.getUTCMonth() + 1,
    day: d.getUTCDate(),
    hour: d.getUTCHours(),
    minute: d.getUTCMinutes(),
    second: d.getUTCSeconds(),
    /** 0 is Sunday */
    weekday: d.getUTCDay(),
  }
}

export const dateText = (t: Time) => { const p = parts(t); return `${p.year}-${pad(p.month)}-${pad(p.day)}` }
export const clockText = (t: Time, seconds = false) => { const p = parts(t); return `${pad(p.hour)}:${pad(p.minute)}${seconds ? `:${pad(p.second)}` : ''}` }
export const fullText = (t: Time) => `${dateText(t)} ${clockText(t, true)}`
export const startOfDay = (t: Time) => Math.floor(t / DAY) * DAY

let base = Date.now() - new Date().getTimezoneOffset() * MINUTE
let baseAt = performance.now()
const current = ref<Time>(base)

/** The time on the server, updated every second */
export const now = readonly(current)

const tick = () => { current.value = Math.floor((base + performance.now() - baseAt) / SECOND) * SECOND }

export function syncClock(text: string) {
  const time = parse(text)
  if (time === null) return
  base = time
  baseAt = performance.now()
  tick()
}

export const startClock = () => setInterval(tick, SECOND)

/** A moment as people say it: 14:30:00 today, then 明天 01:30, 12-20 03:00, 2025-12-20 03:00 */
export function momentText(t: Time, at: Time = now.value): string {
  const days = Math.round((startOfDay(t) - startOfDay(at)) / DAY)
  if (days === 0) return clockText(t, true)
  if (days === 1) return `明天 ${clockText(t)}`
  if (days === -1) return `昨天 ${clockText(t)}`
  const text = `${dateText(t)} ${clockText(t)}`
  return parts(t).year === parts(at).year ? text.slice(5) : text
}

/** Like momentText, for the middle of a sentence */
export function spokenText(t: Time, at: Time = now.value): string {
  return startOfDay(t) === startOfDay(at) ? `今天 ${clockText(t, true)}` : momentText(t, at)
}

/** 3 分钟后, 10 分钟前 */
export function distanceText(t: Time, at: Time = now.value): string {
  const gap = Math.abs(t - at)
  const text =
    gap < MINUTE ? `${Math.round(gap / SECOND)} 秒`
    : gap < HOUR ? `${Math.floor(gap / MINUTE)} 分钟`
    : gap < DAY ? `${Math.floor(gap / HOUR)} 小时`
    : `${Math.floor(gap / DAY)} 天`
  return `${text}${t >= at ? '后' : '前'}`
}

/** 3 天 4 小时, 2 小时 5 分钟, 不到 1 分钟 */
export function spanText(span: number): string {
  const minutes = Math.max(0, Math.floor(span / MINUTE))
  const hours = Math.floor(minutes / 60)
  if (hours >= 24) return `${Math.floor(hours / 24)} 天 ${hours % 24} 小时`
  if (hours) return `${hours} 小时 ${minutes % 60} 分钟`
  return minutes ? `${minutes} 分钟` : '不到 1 分钟'
}

/** 10 分钟, 24 小时, 90 秒 */
export function durationText(seconds: number): string {
  for (const [size, unit] of [[86400, '天'], [3600, '小时'], [60, '分钟']] as const) {
    if (seconds >= size && seconds % size === 0) return `${seconds / size} ${unit}`
  }
  return `${seconds} 秒`
}

/** Convert between the form of the server and the one of datetime-local inputs */
export const toInput = (text: string | null | undefined) => text?.replace(' ', 'T') ?? ''
export const fromInput = (text: string) => (text ? (text.length === 16 ? `${text}:00` : text).replace('T', ' ') : null)
