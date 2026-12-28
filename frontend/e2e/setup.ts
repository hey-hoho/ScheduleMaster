import { request, type FullConfig } from '@playwright/test'
import { INITIAL_PASSWORD, PASSWORD, STATE, USER } from './env'

/** Sign in once; every test starts with this session. A new database still has the initial password, which has to be changed first. */
export default async function setup(config: FullConfig) {
  const context = await request.newContext({ baseURL: config.projects[0]!.use.baseURL })
  const post = async (path: string, data: object) => (await context.post(`/console-api/${path}`, { data })).json()
  const signIn = (password: string) => post('session', { userName: USER, password })
  let result = await signIn(PASSWORD)
  if (!result.success && (await signIn(INITIAL_PASSWORD)).success) {
    result = await post('session/password', { current: INITIAL_PASSWORD, password: PASSWORD })
    if (result.success) result = await signIn(PASSWORD)
  }
  if (!result.success) throw new Error(`Cannot sign in as ${USER}: ${result.message}`)
  await context.storageState({ path: STATE })
  await context.dispose()
}
