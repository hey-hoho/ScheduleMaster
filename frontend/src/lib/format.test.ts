import { describe, expect, it } from 'vitest'
import { reasonOf, splitLog } from './format'

describe('log texts', () => {
  it('finds the reason behind the wrapper of .NET', () => {
    expect(reasonOf('任务"a"运行失败！，ERROR：One or more errors occurred. (Connection refused (127.0.0.1:9))')).toBe('Connection refused (127.0.0.1:9)')
    expect(reasonOf('任务"a"运行失败！，ERROR：The operation was canceled.')).toBe('The operation was canceled.')
  })
  it('tells what happened from why', () => {
    expect(splitLog('任务"a"运行失败！，ERROR：no')).toEqual(['任务"a"运行失败！', 'no'])
    expect(splitLog('任务[a]运行成功！用时1ms')).toEqual(['任务[a]运行成功！用时1ms', ''])
  })
})
