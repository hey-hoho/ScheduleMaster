import { http } from './http'

export interface User { id: number; userName: string; realName: string; phone: string | null; email: string | null; status: number; createTime: string; lastLogin: string | null }
export interface Session { id: number; userName: string; realName: string; email: string | null; version: string; /** The password is an initial one; nothing else works until it is changed */ mustChangePassword: boolean }

export const TaskStatus = { stopped: 0, running: 1, paused: 2 } as const
export const TaskType = { assembly: 1, http: 2 } as const
export const RunResult = { none: 0, success: 1, failed: 2, conflict: 3, missed: 4 } as const
export const DelayedStatus = { voided: 0, created: 1, ready: 2, done: 3, failed: 4 } as const
/** Only a running node takes tasks */
export const NodeStatus = { offline: 0, idle: 1, running: 2, stopping: 3, starting: 4, resting: 5 } as const
export const LogCategory = { info: 1, warn: 2, error: 3 } as const

/** Slots of five minutes from midnight */
export interface Today { done: number[]; failed: number[]; missed: number[]; pending: number[]; failedCount: number }
export const SLOT_MINUTES = 5

export interface TaskRow {
  id: string; title: string; metaType: number; runLoop: boolean; cron: string | null; startDate: string | null; endDate: string | null
  status: number; runCount: number; workers: string[]; lastRun: string | null; lastResult: number | null; nextRun: string | null; today: Today
}
export interface TaskPage { total: number; counts: { all: number; failed: number; running: number; paused: number; stopped: number }; rows: TaskRow[] }
export interface Param { key: string; value: string; remark: string }
export interface TaskDetail {
  view: TaskRow; remark: string | null; createTime: string; createUserName: string | null
  assemblyName: string | null; className: string | null
  method: string | null; url: string | null; contentType: string | null; headers: Param[]; body: string | null; bodyParams: Param[]
  params: Param[]; keepers: { id: number; realName: string; hasEmail: boolean }[]; nexts: { id: string; title: string }[]
  /** The tasks that run this one when they succeed */
  previous: { id: string; title: string }[]
}
export interface WorkerOption { name: string; status: number }
export interface TaskOptions { workers: WorkerOption[]; users: { id: number; userName: string; realName: string; hasEmail: boolean }[]; tasks: { id: string; title: string }[] }
export interface TaskForm {
  title: string; remark: string; metaType: number; runLoop: boolean; cron: string; startDate: string | null; endDate: string | null
  assemblyName: string; className: string; method: string; url: string; contentType: string; headers: Param[]; body: string; bodyParams: Param[]
  workers: string[]; params: Param[]; keepers: number[]; nexts: string[]; runNow: boolean
}
export interface CronPreview { times: string[]; day: string; slots: number[]; dayCount: number }
export interface PackageInfo { name: string; size: number; time: string }
export interface Bounded<T> { total: number; more: boolean; rows: T[] }
export const TriggerType = { unknown: 0, plan: 1, manual: 2, task: 3 } as const
export interface Trace {
  id: string; node: string; start: string; end: string | null; seconds: number; result: number
  /** What started the run: the id is that of the task that triggered it, null when it is gone; the name is its title or a user */
  triggerType: number; triggerId: string | null; triggerName: string | null
}
export interface Log { id: number; category: number; message: string; stackTrace: string | null; node: string; scheduleId: string | null; time: string }

export interface NodeView { name: string; type: string; machine: string | null; /** Null until a node of an older version has started again */ machineId: string | null; protocol: string; host: string; status: number; /** What the administrator wants, also while it is offline */ enabled: boolean; lastUpdate: string | null; startTime: string | null; priority: number; maxConcurrency: number; /** Only in the list of nodes */ tasks: number | null; busy: number }

export type Attention =
  | { kind: 'task-failed'; id: string; title: string; time: string; today: number; nextRun: string | null; error: string | null }
  | { kind: 'task-missed'; count: number; id: string; title: string; time: string }
  | { kind: 'task-no-worker'; count: number; id: string; title: string }
  | { kind: 'node-offline'; name: string; time: string | null }
  | { kind: 'no-worker' | 'more-failed' | 'delayed-failed'; count: number }
export interface Dashboard {
  tasks: number
  today: { total: number; failed: number; pending: number }
  total: { success: number; failed: number }
  attention: Attention[]
  timeline: TaskRow[]
  upcoming: { id: string; title: string; time: string; workers: string[] }[]
  nodes: NodeView[]
  days: { date: string; success: number; failed: number }[]
}

export interface DelayedSettings { absolute: boolean; retryTimes: number; retrySeconds: number }
export interface DelayedRow {
  id: string; sourceApp: string; topic: string; contentKey: string; status: number; delayTimeSpan: number; delayAbsoluteTime: string
  createTime: string; executeTime: string | null; finishTime: string | null; retries: number; workers: string[]; due: string | null
}
export interface DelayedDetail extends DelayedRow {
  createUserName: string | null; remark: string | null; notifyUrl: string; notifyDataType: string; notifyBody: string; settings: DelayedSettings; logs: Log[]
}
export interface DelayedForm {
  sourceApp: string; topic: string; contentKey: string; delaySeconds: number; delayTime: string | null; notifyUrl: string
  contentType: string; body: string; bodyParams: Param[]; workers: string[]
}
/** waiting: the nodes that did not answer and load the task later */
export interface Started { id: string; started: boolean | null; reason: string | null; waiting?: string[] | null }

const task = (id: string) => `tasks/${encodeURIComponent(id)}`
const delayed = (id: string) => `delayed-tasks/${encodeURIComponent(id)}`

export const api = {
  session: () => http.get<Session>('session'),
  login: (userName: string, password: string) => http.post<Session>('session', { userName, password }),
  logout: () => http.delete('session'),
  changePassword: (current: string, password: string) => http.post('session/password', { current, password }),

  dashboard: () => http.get<Dashboard>('dashboard'),

  tasks: (query: { tab?: string; title?: string; worker?: string; mine?: boolean; page: number; size: number }) => http.get<TaskPage>('tasks', query),
  taskOptions: () => http.get<TaskOptions>('tasks/options'),
  task: (id: string) => http.get<TaskDetail>(task(id)),
  createTask: (form: TaskForm) => http.post<Started>('tasks', form),
  editTask: (id: string, form: TaskForm) => http.put(task(id), form),
  taskAction: (id: string, action: 'start' | 'pause' | 'resume' | 'stop' | 'run') => http.post<{ waiting?: string[] | null } | null>(`${task(id)}/${action}`),
  deleteTask: (id: string) => http.delete(task(id)),
  cronPreview: (cron: string, startDate: string | null, endDate: string | null) => http.get<CronPreview>('tasks/cron-preview', { cron, startDate, endDate }),
  traces: (id: string, query: { result?: number | ''; from?: string; to?: string; page: number; size: number }) => http.get<Bounded<Trace>>(`${task(id)}/traces`, query),
  traceLogs: (id: string, trace: string) => http.get<Log[]>(`${task(id)}/traces/${trace}/logs`),
  package: (name: string) => http.get<PackageInfo | null>('packages', { name }),
  uploadPackage: (file: File) => {
    const body = new FormData()
    body.append('file', file)
    return http.post<{ name: string; assembly: string }>('packages', body)
  },

  delayedTasks: (query: { status?: number | ''; topic?: string; contentKey?: string; worker?: string; from?: string; to?: string; page: number; size: number }) =>
    http.get<{ total: number; counts: Record<string, number>; rows: DelayedRow[] }>('delayed-tasks', query),
  delayedDue: () => http.get<{ from: string; more: boolean; rows: { id: string; topic: string; contentKey: string; time: string }[] }>('delayed-tasks/due'),
  delayedOptions: () => http.get<{ workers: WorkerOption[]; settings: DelayedSettings }>('delayed-tasks/options'),
  delayedTask: (id: string) => http.get<DelayedDetail>(delayed(id)),
  createDelayed: (form: DelayedForm) => http.post<Started>('delayed-tasks', form),
  delayedAction: (id: string, action: 'execute' | 'reset' | 'void') => http.post(`${delayed(id)}/${action}`),

  nodes: () => http.get<NodeView[]>('nodes'),
  node: (name: string) => http.get<NodeView>('nodes/item', { name }),
  editNode: (name: string, priority: number | '') => http.put('nodes/item', { priority }, { name }),
  nodeAction: (name: string, action: 'enable' | 'disable') => http.post<{ status: number }>(`nodes/${action}`, undefined, { name }),
  deleteNode: (name: string) => http.delete('nodes/item', { name }),

  users: (query: { name?: string; page: number; size: number }) => http.get<{ total: number; all: number; locked: number; rows: User[] }>('users', query),
  user: (id: string) => http.get<User>(`users/${encodeURIComponent(id)}`),
  addUser: (form: object) => http.post('users', form),
  editUser: (id: string, form: object) => http.put(`users/${encodeURIComponent(id)}`, form),
  userAction: (id: number, action: 'enable' | 'disable' | 'reset-password') => http.post(`users/${id}/${action}`),
  deleteUser: (id: number) => http.delete(`users/${id}`),

  settings: () => http.get<{ values: Record<string, string>; hasPassword: boolean }>('settings'),
  saveSettings: (values: Record<string, string>) => http.put('settings', values),
  testEmail: (form: object) => http.post<{ to: string }>('settings/test-email', form),

  logs: (query: { taskId?: string; category?: number | ''; from?: string; to?: string; page: number; size: number }) => http.get<Bounded<Log>>('logs', query),
  clearLogs: (form: { category: number | null; systemOnly: boolean; taskId: string | null; from: string | null; to: string }) => http.post<{ count: number }>('logs/clear', form),
}
