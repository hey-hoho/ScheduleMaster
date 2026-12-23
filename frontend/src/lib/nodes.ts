import { api, NodeStatus, type NodeView } from './api'
import { ask, progress, toast } from './feedback'
import { momentText, parse } from './time'

/** 2 个在忙，1 个空闲，1 个下线 */
export function nodeSummary(nodes: NodeView[]) {
  const busy = nodes.filter((x) => x.busy > 0).length
  const parts = [
    [busy, '在忙'],
    [nodes.filter((x) => x.status === NodeStatus.running && !x.busy).length, '待命'],
    [nodes.filter((x) => x.status === NodeStatus.starting).length, '启动中'],
    [nodes.filter((x) => x.status === NodeStatus.resting && !x.busy).length, '正在休息'],
    [nodes.filter((x) => x.status === NodeStatus.idle).length, '空闲'],
    [nodes.filter((x) => x.status === NodeStatus.stopping && !x.busy).length, '正在退出'],
    [nodes.filter((x) => x.status === NodeStatus.offline).length, '下线'],
  ] as const
  return parts.filter(([n]) => n > 0).map(([n, text]) => `${n} 个${text}`).join('，')
}

export function lostText(node: Pick<NodeView, 'name' | 'lastUpdate'>) {
  const at = parse(node.lastUpdate)
  return at === null ? `${node.name} 失去连接` : `${node.name} 从 ${momentText(at).replace(/^(\d\d:\d\d):\d\d$/, '$1')} 起失去连接`
}

export function useNodeActions(changed: () => unknown) {
  async function enable(name: string) {
    const done = await progress(`正在启用 ${name}…`, () => api.nodeAction(name, 'enable'), `${name} 没有启用成功`, () => void enable(name))
    if (done) {
      const { status } = done.value
      toast('ok', `${name} 已启用`, status === NodeStatus.running ? '可以接收任务了' : status === NodeStatus.offline ? '它上线后就会接收任务' : '正在启动，稍后就能接收任务')
    }
    await changed()
  }

  async function rest(name: string) {
    let status: number = NodeStatus.idle
    if (await ask({
      kind: 'warn', red: false, title: `让 ${name} 休息？`,
      list: ['先等正在运行的任务结束，再停止调度', '休息期间不会接收新任务，重启后也一样', '之后可以随时重新启用'],
      ok: '开始休息', doing: '正在停止调度…', work: async () => { status = (await api.nodeAction(name, 'disable')).status },
    })) {
      if (status === NodeStatus.resting) toast('ok', `${name} 正在休息`, '等正在运行的任务结束，就会变成空闲')
      else if (status === NodeStatus.offline) toast('ok', `${name} 已设为休息`, '它上线后会保持空闲')
      else toast('ok', `${name} 已进入空闲`)
    }
    await changed()
  }

  async function remove(name: string) {
    if (await ask({
      kind: 'warn', title: `删除节点 ${name}？`, list: ['节点会从列表中移除', '所有任务的执行节点里也会去掉它', '它的 worker 程序再次启动时，会重新出现在列表里'],
      ok: '删除节点', doing: '正在删除…', work: () => api.deleteNode(name),
    })) toast('ok', `节点 ${name} 已删除`)
    await changed()
  }

  return { enable, rest, remove }
}
