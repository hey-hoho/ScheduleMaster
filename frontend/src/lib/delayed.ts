import { api, DelayedStatus, type DelayedRow, type DelayedSettings } from './api'
import { ask, toast } from './feedback'
import { distanceText, momentText, now, parse, SECOND } from './time'

type Named = Pick<DelayedRow, 'id' | 'topic' | 'contentKey'>

/** When it ran or will run, and a remark */
export function dueText(task: DelayedRow, absolute: boolean): [string, string] {
  const planned = absolute ? parse(task.delayAbsoluteTime)! : parse(task.createTime)! + task.delayTimeSpan * SECOND
  const ran = parse(task.executeTime)
  switch (task.status) {
    case DelayedStatus.ready: {
      const due = parse(task.due)
      // After a reset the worker counts again, which the task does not record
      return due === null ? ['等待执行', planned < now.value ? '已重置或正在排队' : ''] : [momentText(due), task.retries ? `第 ${task.retries} 次重试，${distanceText(due)}` : distanceText(due)]
    }
    case DelayedStatus.done: { const at = parse(task.finishTime) ?? ran ?? planned; return [momentText(at), distanceText(at)] }
    case DelayedStatus.failed: return [momentText(ran ?? planned), '回调失败，已停止重试']
    case DelayedStatus.voided: return [momentText(planned), '已取消执行']
    default: return [momentText(planned), '还没有交给节点']
  }
}

/** 10、20、30 */
export const waits = (s: DelayedSettings) => Array.from({ length: Math.min(s.retryTimes, 6) }, (_, i) => (i + 1) * s.retrySeconds).join('、') + (s.retryTimes > 6 ? '…' : '')

export function useDelayedActions(changed: () => unknown) {
  async function void_(task: Named) {
    if (await ask({
      kind: 'warn', title: '作废这个延时任务？', list: [`${task.topic}，${task.contentKey}`, '到时间后不会再回调', '需要时可以点“重置”重新等待执行'],
      ok: '作废任务', doing: '正在作废…', work: () => api.delayedAction(task.id, 'void'),
    })) toast('ok', '延时任务已作废', task.contentKey)
    await changed()
  }
  async function execute(task: Named) {
    if (await ask({
      kind: 'info', title: '现在执行这个延时任务？', list: [`${task.topic}，${task.contentKey}`, '会马上向回调地址发送一次请求'],
      ok: '立即执行', doing: '正在回调…', work: () => api.delayedAction(task.id, 'execute'),
    })) toast('ok', '回调成功', task.contentKey)
    await changed()
  }
  async function reset(task: Named) {
    if (await ask({
      kind: 'info', title: '重置这个延时任务？', list: [`${task.topic}，${task.contentKey}`, '任务会重新等待执行，到时间后再次回调', '请确认业务接口可以重复处理'],
      ok: '重置任务', doing: '正在重置…', work: () => api.delayedAction(task.id, 'reset'),
    })) toast('ok', '延时任务已重置', task.contentKey)
    await changed()
  }
  return { void: void_, execute, reset }
}
