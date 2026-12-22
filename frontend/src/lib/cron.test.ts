import { describe, expect, it } from 'vitest'
import { describeCron, toCron, toPlan, type Plan } from './cron'

describe('describeCron', () => {
  it.each([
    ['0 0/5 * * * ?', '每 5 分钟'],
    ['0 */15 * * * ?', '每 15 分钟'],
    ['0 * * * * ?', '每分钟'],
    ['0/10 * * * * ?', '每 10 秒'],
    ['0 0 * * * ?', '每小时整点'],
    ['0 15,45 * * * ?', '每小时第 15、45 分钟'],
    ['0 30 1 * * ?', '每天 01:30'],
    ['0 0 9,18 * * ?', '每天 09:00、18:00'],
    ['5 0 9 * * ?', '每天 09:00:05'],
    ['0 0 0/6 * * ?', '每 6 小时'],
    ['0 0 2 ? * SUN', '每周日 02:00'],
    ['0 0 2 ? * 2-6', '每周一至周五 02:00'],
    ['0 0 2 ? * MON,WED', '每周一、周三 02:00'],
    ['0 0/30 * ? * MON-FRI', '每周一至周五，每 30 分钟'],
    ['0 0 1 1 * ?', '每月 1 日 01:00'],
    ['0 0 1 L * ? *', '每月最后一天 01:00'],
  ])('%s is %s', (cron, text) => expect(describeCron(cron)).toBe(text))

  it.each(['', 'abc', '0 0/7 * * * ?', '0 0 8-18 * * ?', '0 0 1 1 1 ?', '0 0 1 ? * 6#3', '0 0 1 * * ? 2027', '0 0 1 0 * ?'])(
    'has no words for "%s"', (cron) => expect(describeCron(cron)).toBeNull())
})

describe('plans', () => {
  const base: Plan = { mode: 'daily', every: 5, minute: 30, time: '09:05', weekday: 1 }

  it.each(['minutes', 'hourly', 'daily', 'weekly'] as const)('%s survives the way to cron and back', (mode) => {
    const plan = { ...base, mode }
    expect({ ...plan, ...toPlan(toCron(plan)) }).toEqual(plan)
  })

  it.each(['0 0 9,18 * * ?', '5 0 9 * * ?', '0 0 1 1 * ?', '0 0/7 * * * ?', 'x'])('%s has to be edited as text', (cron) =>
    expect(toPlan(cron)).toEqual({ mode: 'custom' }))
})
