import { api, RunResult, TaskStatus, TaskType, type TaskRow, type Today } from './api'
import { describeCron } from './cron'
import { ask, progress, report, toast } from './feedback'
import { DAY, distanceText, momentText, now, parse } from './time'

export const typeText = (type: number) => (type === TaskType.http ? 'HTTP 任务' : '程序集任务')

/** 每 5 分钟, or 只运行一次 */
export function ruleText(task: Pick<TaskRow, 'runLoop' | 'cron'>) {
  return task.runLoop ? (describeCron(task.cron) ?? '自定义规则') : '只运行一次'
}

export function onceText(task: Pick<TaskRow, 'startDate'>) {
  const at = parse(task.startDate)
  return at === null ? '启动后立即运行' : momentText(at)
}

export const hasRunsToday = (today: Today) => today.done.length + today.failed.length + today.missed.length + today.pending.length > 0

/** What stands in the column of the next run: the time and a remark */
export function nextText(task: TaskRow): [string, string?] {
  if (task.status === TaskStatus.paused) return ['暂停中']
  if (task.status === TaskStatus.stopped) return ['未安排']
  const at = parse(task.nextRun)
  return at === null ? ['不再运行'] : [momentText(at), distanceText(at)]
}

export const failedLast = (task: TaskRow) => task.lastResult === RunResult.failed

/** Some nodes did not answer when the task was started */
export const waitingText = (nodes?: string[] | null) => (nodes?.length ? `${nodes.join('、')} 暂时没有响应，恢复后会自动加载` : undefined)

type Named = { id: string; title: string }

/** The operations on a task, with the questions and the news around them */
export function useTaskActions(changed: () => unknown) {
  async function switchTo(task: Named, action: 'pause' | 'resume', undo = true) {
    try {
      await api.taskAction(task.id, action)
    } catch (e) {
      report(e, `“${task.title}”没有${action === 'pause' ? '暂停' : '恢复'}成功`)
      return
    }
    const back = undo ? { label: '撤销', run: () => void switchTo(task, action === 'pause' ? 'resume' : 'pause', false) } : undefined
    if (action === 'pause') toast('ok', `“${task.title}”已暂停`, '恢复之前不会再运行', back)
    else toast('ok', `“${task.title}”已恢复运行`, undefined, back)
    await changed()
  }

  async function start(task: Named) {
    const done = await progress(`正在启动“${task.title}”…`, () => api.taskAction(task.id, 'start'), `“${task.title}”没有启动成功`)
    if (!done) return
    toast('ok', `“${task.title}”已启动`, waitingText(done.value?.waiting) ?? '会按设定的时间运行')
    await changed()
  }

  async function run(task: Named) {
    if (!(await ask({
      kind: 'info', title: `现在运行“${task.title}”？`, text: '会马上执行一次，不影响原来的运行计划。',
      ok: '立即运行', doing: '正在提交…', work: () => api.taskAction(task.id, 'run'),
    }))) return
    toast('ok', `“${task.title}”已开始运行`, '结果稍后可以在运行日志里查看')
    // The record of the run appears a moment later
    setTimeout(changed, 1500)
  }

  async function stop(task: Named) {
    if (!(await ask({
      kind: 'warn', title: `停止“${task.title}”？`, list: ['任务不再按计划运行', '停止后可以编辑，也可以重新启动'],
      ok: '停止任务', doing: '正在停止…', work: () => api.taskAction(task.id, 'stop'),
    }))) return
    toast('ok', `“${task.title}”已停止`)
    await changed()
  }

  async function remove(task: Named) {
    if (!(await ask({
      kind: 'warn', title: `删除“${task.title}”？`, text: '任务会从列表中移除，在页面上无法恢复。',
      ok: '删除任务', doing: '正在删除…', work: () => api.deleteTask(task.id),
    }))) return false
    toast('ok', `“${task.title}”已删除`)
    await changed()
    return true
  }

  return { pause: (task: Named) => switchTo(task, 'pause'), resume: (task: Named) => switchTo(task, 'resume'), start, run, stop, remove }
}

/** On a narrow screen, begin a scrolling time line shortly before the present */
export const vShowNow = {
  mounted(el: HTMLElement) {
    const room = el.scrollWidth - el.clientWidth
    if (room > 0) el.scrollLeft = Math.min(room, Math.max(0, ((now.value % DAY) / DAY) * el.scrollWidth - el.clientWidth / 2))
  },
}

/** Where the present is on a strip of the day */
export const dayPercent = () => `${(((now.value % DAY) / DAY) * 100).toFixed(2)}%`
