import { request, type FullConfig } from '@playwright/test'
import { PASSWORD, STATE, USER } from './env'

/** Sign in once; every test starts with this session */
export default async function setup(config: FullConfig) {
  const context = await request.newContext({ baseURL: config.projects[0]!.use.baseURL })
  const response = await context.post('/console-api/session', { data: { userName: USER, password: PASSWORD } })
  const result = await response.json()
  if (!result.success) throw new Error(`Cannot sign in as ${USER}: ${result.message}`)
  await context.storageState({ path: STATE })
  await context.dispose()
}
