/** Says in words when a Quartz cron expression fires. Expressions beyond the everyday ones have no description. */
const WEEKDAYS = ['日', '一', '二', '三', '四', '五', '六']
const NAMES = ['SUN', 'MON', 'TUE', 'WED', 'THU', 'FRI', 'SAT']

const pad = (n: number) => String(n).padStart(2, '0')
const any = (x: string) => x === '*' || x === '?'

function numbers(text: string, max: number): number[] | null {
  const list = text.split(',').map((x) => (/^\d{1,2}$/.test(x) ? Number(x) : NaN))
  return list.every((x) => x <= max) ? list : null
}

// Matches 0/5 as well as */5
function step(text: string, size: number): number | null {
  const m = /^(?:\*|0)\/(\d{1,2})$/.exec(text)
  const n = m ? Number(m[1]) : 0
  return n > 0 && size % n === 0 ? n : null
}

function weekday(text: string): number | null {
  const name = NAMES.indexOf(text.toUpperCase())
  if (name >= 0) return name
  // Quartz counts from Sunday = 1
  return /^[1-7]$/.test(text) ? Number(text) - 1 : null
}

function days(dom: string, month: string, dow: string): string | null {
  if (month !== '*') return null
  if (any(dom) && any(dow)) return '每天'
  if (any(dow)) {
    if (dom === 'L') return '每月最后一天'
    const list = numbers(dom, 31)
    return list?.every((x) => x > 0) ? `每月 ${list.join('、')} 日` : null
  }
  if (!any(dom)) return null
  const range = dow.split('-')
  if (range.length === 2) {
    const [a, b] = range.map(weekday)
    return a == null || b == null ? null : `每周${WEEKDAYS[a]}至周${WEEKDAYS[b]}`
  }
  const list = dow.split(',').map(weekday)
  return list.every((x) => x !== null) ? `每${list.map((x) => `周${WEEKDAYS[x!]}`).join('、')}` : null
}

export function describeCron(cron: string | null | undefined): string | null {
  const f = (cron ?? '').trim().split(/\s+/)
  if (f.length !== 6 && !(f.length === 7 && f[6] === '*')) return null
  const [s, m, h, dom, month, dow] = f as [string, string, string, string, string, string]
  const day = days(dom, month, dow)
  if (!day) return null
  const prefix = day === '每天' ? '' : `${day}，`

  if (m === '*' && h === '*') {
    if (s === '*') return `${prefix}每秒`
    const n = step(s, 60)
    if (n) return `${prefix}每 ${n} 秒`
    return numbers(s, 59)?.length === 1 ? `${prefix}每分钟` : null
  }
  const seconds = numbers(s, 59)
  if (seconds?.length !== 1) return null
  const minutes = numbers(m, 59)
  if (h === '*') {
    const n = step(m, 60)
    if (n) return `${prefix}${n === 1 ? '每分钟' : `每 ${n} 分钟`}`
    if (!minutes) return null
    return prefix + (minutes.length === 1 && minutes[0] === 0 ? '每小时整点' : `每小时第 ${minutes.join('、')} 分钟`)
  }
  if (minutes?.length !== 1) return null
  const every = step(h, 24)
  if (every) return `${prefix}每 ${every} 小时${minutes[0] ? `的第 ${minutes[0]} 分钟` : ''}`
  const hours = numbers(h, 23)
  if (!hours) return null
  const tail = seconds[0] ? `:${pad(seconds[0])}` : ''
  return `${day} ${hours.map((x) => `${pad(x)}:${pad(minutes[0]!)}${tail}`).join('、')}`
}

export type RunMode = 'minutes' | 'hourly' | 'daily' | 'weekly' | 'once' | 'custom'

/** What the sentence in the task form is made of */
export interface Plan {
  mode: RunMode
  every: number
  minute: number
  time: string
  weekday: number
}

export const MINUTE_STEPS = [1, 2, 3, 5, 10, 15, 20, 30]

export function toCron(plan: Plan): string {
  const [h, m] = plan.time.split(':').map(Number) as [number, number]
  switch (plan.mode) {
    case 'minutes': return `0 0/${plan.every} * * * ?`
    case 'hourly': return `0 ${plan.minute} * * * ?`
    case 'daily': return `0 ${m} ${h} * * ?`
    case 'weekly': return `0 ${m} ${h} ? * ${NAMES[plan.weekday]}`
    default: return ''
  }
}

/** Find the sentence for an expression, so that editing a task starts from the same choices */
export function toPlan(cron: string): Partial<Plan> & { mode: RunMode } {
  const f = cron.trim().split(/\s+/)
  const [s, m, h, dom, month, dow] = f
  if (f.length !== 6 || s !== '0' || month !== '*') return { mode: 'custom' }
  const n = step(m!, 60)
  const minute = numbers(m!, 59)
  const everyDay = (dom === '*' && dow === '?') || (dom === '?' && dow === '*')
  if (everyDay && h === '*') {
    if (n && MINUTE_STEPS.includes(n)) return { mode: 'minutes', every: n }
    return minute?.length === 1 ? { mode: 'hourly', minute: minute[0] } : { mode: 'custom' }
  }
  const hour = numbers(h!, 23)
  if (minute?.length !== 1 || hour?.length !== 1) return { mode: 'custom' }
  const time = `${pad(hour[0]!)}:${pad(minute[0]!)}`
  if (everyDay) return { mode: 'daily', time }
  const day = weekday(dow!)
  return dom === '?' && day !== null ? { mode: 'weekly', time, weekday: day } : { mode: 'custom' }
}
