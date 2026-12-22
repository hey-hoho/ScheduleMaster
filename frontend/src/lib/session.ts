import { ref } from 'vue'
import { api, type Session } from './api'

/** The signed-in user; undefined until the server was asked */
export const session = ref<Session | null | undefined>()

export async function loadSession() {
  if (session.value === undefined) session.value = await api.session().catch((e) => { if (e.status === 401) return null; throw e })
  return session.value
}
