import { api, NodeStatus, type NodeView } from './api'
import { ask, progress, toast } from './feedback'
import { momentText, parse } from './time'

/** 2 个在忙，1 个空闲，1 个下线 */
export function nodeSummary(nodes: NodeView[]) {
  const busy = nodes.filter((x) => x.busy > 0).length
  const parts = [
    [busy, '在忙'],
    [nodes.filter((x) => x.status === NodeStatus.running && !x.busy).length, '待命'],
    [nodes.filter((x) => x.status === NodeStatus.idle).length, '空闲'],
    [nodes.filter((x) => x.status === NodeStatus.offline).length, '下线'],
  ] as const
  return parts.filter(([n]) => n > 0).map(([n, text]) => `${n} 个${text}`).join('，')
}

export function lostText(node: Pick<NodeView, 'name' | 'lastUpdate'>) {
  const at = parse(node.lastUpdate)
  return at === null ? `${node.name} 还没有连接` : `${node.name} 从 ${momentText(at).replace(/^(\d\d:\d\d):\d\d$/, '$1')} 起失去连接`
}

export function useNodeActions(changed: () => unknown) {
  async function connect(name: string) {
    const done = await progress(`正在连接 ${name}…`, () => api.nodeAction(name, 'connect'), `没有连上 ${name}`, () => void connect(name))
    if (done) toast('ok', `${name} 已连接`, '点“启用”后开始接收任务')
    await changed()
  }

  async function enable(name: string) {
    const done = await progress(`正在启用 ${name}…`, () => api.nodeAction(name, 'enable'), `${name} 没有启用成功`, () => void enable(name))
    if (done) toast('ok', `${name} 已启用`, '可以接收任务了')
    await changed()
  }

  async function rest(name: string) {
    if (await ask({
      kind: 'warn', red: false, title: `让 ${name} 休息？`,
      list: ['先等正在运行的任务结束，再停止调度', '休息期间不会接收新任务', '之后可以随时重新启用'],
      ok: '开始休息', doing: '正在等任务结束…', work: () => api.nodeAction(name, 'disable'),
    })) toast('ok', `${name} 已进入空闲`)
    await changed()
  }

  async function remove(name: string) {
    if (await ask({
      kind: 'warn', title: `删除节点 ${name}？`, list: ['节点会从列表中移除', '所有任务的执行节点里也会去掉它'],
      ok: '删除节点', doing: '正在删除…', work: () => api.deleteNode(name),
    })) toast('ok', `节点 ${name} 已删除`)
    await changed()
  }

  return { connect, enable, rest, remove }
}
