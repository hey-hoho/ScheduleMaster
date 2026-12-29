import { describe, expect, it } from 'vitest'
import { isTimeout, reasonOf, splitLog } from './format'

describe('log texts', () => {
  it('finds the reason behind the wrapper of .NET', () => {
    expect(reasonOf('任务"a"运行失败！，ERROR：One or more errors occurred. (Connection refused (127.0.0.1:9))')).toBe('Connection refused (127.0.0.1:9)')
    expect(reasonOf('任务"a"运行失败！，ERROR：The operation was canceled.')).toBe('The operation was canceled.')
  })
  it('knows a request that took too long, also in older logs', () => {
    const log = (why: string, stackTrace: string | null = null) => ({ message: `任务"a"运行失败！，ERROR：One or more errors occurred. (${why})`, stackTrace })
    expect(isTimeout(log('请求超过10秒没有响应'))).toBe(true)
    expect(isTimeout(log('The request was canceled due to the configured HttpClient.Timeout of 10 seconds elapsing.'))).toBe(true)
    expect(isTimeout(log('A task was canceled.', 'The request was canceled due to the configured HttpClient.Timeout of 10 seconds elapsing.'))).toBe(true)
    expect(isTimeout(log('A task was canceled.'))).toBe(false)
    expect(isTimeout(log('响应码是404，不是2xx'))).toBe(false)
  })
  it('tells what happened from why', () => {
    expect(splitLog('任务"a"运行失败！，ERROR：no')).toEqual(['任务"a"运行失败！', 'no'])
    expect(splitLog('任务[a]运行成功！用时1ms')).toEqual(['任务[a]运行成功！用时1ms', ''])
  })
})
