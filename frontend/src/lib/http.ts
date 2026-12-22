import { syncClock } from './time'

/** What every /console-api endpoint answers */
interface Envelope<T> {
  success: boolean
  message: string | null
  data: T
  errors: Record<string, string> | null
  now: string
}

export class ApiError extends Error {
  constructor(message: string, readonly status: number, readonly errors: Record<string, string> = {}) {
    super(message)
  }
}

export const OFFLINE = '没有连上服务器，请检查网络后重试。'

let onSignedOut = () => {}
export const whenSignedOut = (handler: () => void) => { onSignedOut = handler }

type Query = Record<string, string | number | boolean | null | undefined>

async function send<T>(method: string, path: string, query?: Query, body?: unknown): Promise<T> {
  const params = new URLSearchParams()
  for (const [key, value] of Object.entries(query ?? {})) {
    if (value !== undefined && value !== null && value !== '') params.set(key, String(value))
  }
  const url = `/console-api/${path}${params.size ? `?${params}` : ''}`
  const form = body instanceof FormData
  let response: Response
  try {
    response = await fetch(url, {
      method,
      headers: body === undefined || form ? undefined : { 'Content-Type': 'application/json' },
      body: form ? body : body === undefined ? undefined : JSON.stringify(body),
    })
  } catch {
    throw new ApiError(OFFLINE, 0)
  }
  const result = (await response.json().catch(() => null)) as Envelope<T> | null
  if (!result || typeof result.success !== 'boolean') {
    // A proxy or a master that is starting answers with something else
    throw new ApiError(response.status === 413 ? '文件太大，服务器没有接收。' : `服务器没有正常响应（${response.status}），请稍后再试。`, response.status)
  }
  syncClock(result.now)
  if (response.status === 401) onSignedOut()
  if (!result.success) throw new ApiError(result.message ?? '操作没有成功', response.status, result.errors ?? {})
  return result.data
}

export const http = {
  get: <T>(path: string, query?: Query) => send<T>('GET', path, query),
  post: <T = null>(path: string, body?: unknown, query?: Query) => send<T>('POST', path, query, body ?? {}),
  put: <T = null>(path: string, body: unknown, query?: Query) => send<T>('PUT', path, query, body),
  delete: <T = null>(path: string, query?: Query) => send<T>('DELETE', path, query),
}
