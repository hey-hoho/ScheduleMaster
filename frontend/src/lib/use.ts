import { computed, onBeforeUnmount, onMounted, reactive, ref, shallowRef, watch, type Ref } from 'vue'
import { onBeforeRouteLeave, useRoute, useRouter } from 'vue-router'
import { ApiError } from './http'
import { ask, dialog, messageOf, report } from './feedback'

/** Load data for a page. Refreshing keeps what is shown; only the first load shows the outline. */
export function useLoad<T>(load: () => Promise<T>, options: { every?: number } = {}) {
  const data = shallowRef<T>()
  const error = ref<unknown>()
  const loading = ref(false)
  let turn = 0

  async function reload(silent = false) {
    const mine = ++turn
    loading.value = true
    try {
      const result = await load()
      if (mine !== turn) return
      data.value = result
      error.value = undefined
    } catch (e) {
      if (mine !== turn) return
      if (!(e instanceof ApiError)) console.error(e)
      // One missed refresh does not take away what is on the page
      if (!silent || data.value === undefined) error.value = e
    } finally {
      if (mine === turn) loading.value = false
    }
  }

  onMounted(() => reload())
  if (options.every) {
    const timer = setInterval(() => { if (!document.hidden && !dialog.value && !loading.value) void reload(true) }, options.every)
    onBeforeUnmount(() => clearInterval(timer))
  }
  onBeforeUnmount(() => { turn++ })

  return {
    data, error, loading, reload,
    message: computed(() => (error.value === undefined ? '' : messageOf(error.value))),
    missing: computed(() => error.value instanceof ApiError && error.value.status === 404),
  }
}

/** Filters that live in the address, so that going back and sharing a link keep them */
export function useQuery<T extends Record<string, string>>(defaults: T) {
  const route = useRoute()
  const router = useRouter()
  const path = route.path
  const read = () => Object.fromEntries(Object.entries(defaults).map(([k, v]) => [k, typeof route.query[k] === 'string' ? route.query[k] : v])) as T
  const query = reactive(read()) as T

  watch(() => route.query, () => { if (route.path === path) Object.assign(query, read()) })

  /** Change filters; every change but one of the page starts again at the first page */
  function set(change: Partial<T>) {
    const next: Record<string, string> = { ...query, ...('page' in defaults && !('page' in change) ? { page: '1' } : {}), ...change }
    Object.assign(query, next)
    void router.replace({ query: Object.fromEntries(Object.entries(next).filter(([k, v]) => v !== defaults[k])) })
  }
  return { query, set, clear: () => set({ ...defaults, ...('size' in defaults ? { size: query.size } : {}) } as Partial<T>) }
}

/** Follow a text field, but wait until the typing pauses */
export function useTyped(source: () => string, apply: (value: string) => void) {
  const text = ref(source())
  let timer: ReturnType<typeof setTimeout> | undefined
  watch(source, (value) => { if (value !== text.value.trim()) text.value = value })
  watch(text, (value) => {
    clearTimeout(timer)
    timer = setTimeout(() => { if (value.trim() !== source()) apply(value.trim()) }, 350)
  })
  onBeforeUnmount(() => clearTimeout(timer))
  return text
}

/** Problems of a form by field. The first one gets the focus. */
export function useErrors() {
  const errors = reactive<Record<string, string>>({})
  function show(found: Record<string, string>) {
    for (const key of Object.keys(errors)) delete errors[key]
    Object.assign(errors, found)
    if (!Object.keys(found).length) return false
    // Fields are marked once Vue has rendered the messages
    requestAnimationFrame(() => {
      const el = document.querySelector<HTMLElement>('main [aria-invalid="true"], main [data-invalid="true"]')
      const target = el?.matches('input,select,textarea,button') ? el : el?.querySelector<HTMLElement>('input,select,textarea,button')
      target?.focus()
      el?.scrollIntoView({ block: 'center' })
    })
    return true
  }
  return {
    errors, show,
    clear: (field: string) => { delete errors[field] },
    /** Put the problems the server found next to their fields; anything else becomes a toast */
    fail(e: unknown, failed: string) {
      if (e instanceof ApiError && show(e.errors)) return
      report(e, failed)
    },
  }
}

/** Ask before leaving a form with changes */
export function useUnsaved(value: () => unknown) {
  const saved = ref(JSON.stringify(value()))
  const dirty = computed(() => JSON.stringify(value()) !== saved.value)
  const warn = (e: BeforeUnloadEvent) => { if (dirty.value) e.preventDefault() }
  onMounted(() => addEventListener('beforeunload', warn))
  onBeforeUnmount(() => removeEventListener('beforeunload', warn))
  onBeforeRouteLeave(async (to) => {
    if (!dirty.value || to.path === '/login') return true
    return ask({ kind: 'warn', title: '放弃没有保存的内容？', text: '离开后，刚才填写的内容不会保留。', ok: '放弃并离开', cancel: '继续填写' })
  })
  return { dirty, mark: () => { saved.value = JSON.stringify(value()) } }
}

export type Loaded<T> = Ref<T | undefined>
