import { momentText, parse } from './time'

export const LOG_TABS = [['', '全部'], ['1', '信息'], ['2', '警告'], ['3', '异常']] as const
export const when = (text: string | null, none = '-') => { const t = parse(text); return t === null ? none : momentText(t) }
export const valueOf = (e: Event) => (e.target as HTMLInputElement | HTMLSelectElement).value

/** The reason in the text of an error log, without the wrapper .NET puts around errors of background work */
export const reasonOf = (message: string) => message.replace(/^[\s\S]*?ERROR：/, '').trim().replace(/^One or more errors occurred\. \(([\s\S]*)\)$/, '$1')

/** What happened and why, of a log line */
export function splitLog(message: string): [what: string, why: string] {
  const at = message.indexOf('，ERROR：')
  return at < 0 ? [message, ''] : [message.slice(0, at), reasonOf(message)]
}
