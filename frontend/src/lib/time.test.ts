import { describe, expect, it } from 'vitest'
import { distanceText, durationText, fromInput, fullText, momentText, parse, syncClock, now, toInput } from './time'

const at = parse('2026-12-22 14:32:00')!

describe('time', () => {
  it('reads what the server sends and nothing else', () => {
    expect(fullText(parse('2026-03-29 02:30:00')!)).toBe('2026-03-29 02:30:00')
    expect(fullText(parse('2026-03-29')!)).toBe('2026-03-29 00:00:00')
    expect(parse('2026-02-30')).toBeNull()
    expect(parse(null)).toBeNull()
  })

  it.each([
    ['2026-12-22 14:30:00', '14:30:00'],
    ['2026-12-23 01:30:00', '明天 01:30'],
    ['2026-12-21 17:40:00', '昨天 17:40'],
    ['2026-12-20 03:00:00', '12-20 03:00'],
    ['2027-01-04 03:00:00', '2027-01-04 03:00'],
  ])('%s is said as %s', (text, said) => expect(momentText(parse(text)!, at)).toBe(said))

  it.each([
    ['2026-12-22 14:32:09', '9 秒后'],
    ['2026-12-22 14:35:59', '3 分钟后'],
    ['2026-12-22 12:00:00', '2 小时前'],
    ['2026-12-25 14:32:00', '3 天后'],
  ])('%s is %s', (text, said) => expect(distanceText(parse(text)!, at)).toBe(said))

  it('names whole units only', () => {
    expect([600, 86400, 5400, 90, 7200].map(durationText)).toEqual(['10 分钟', '1 天', '90 分钟', '90 秒', '2 小时'])
  })

  it('converts datetime-local values', () => {
    expect(fromInput('2026-12-23T10:00')).toBe('2026-12-23 10:00:00')
    expect(fromInput('')).toBeNull()
    expect(toInput('2026-12-23 10:00:05')).toBe('2026-12-23T10:00:05')
  })

  it('follows the clock of the server', () => {
    syncClock('2030-01-01 00:00:00')
    expect(fullText(now.value)).toBe('2030-01-01 00:00:00')
  })
})
