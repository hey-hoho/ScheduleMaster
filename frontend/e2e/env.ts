import { join } from 'node:path'

export const USER = process.env.E2E_USER ?? 'admin'
export const PASSWORD = process.env.E2E_PASSWORD ?? 'e2e-password'
/** Of a new installation, and of an account whose password was reset */
export const INITIAL_PASSWORD = '111111'
const output = process.env.E2E_OUTPUT ?? 'test-results'
export const STATE = join('node_modules/.cache', `e2e-${output.replace(/[^\w-]/g, '_')}.json`)
export const SHOTS = process.env.E2E_SCREENSHOTS ?? 'e2e/screenshots'
/** Port of the small server that the tasks of the tests call. The workers must reach it on this machine. */
export const TARGET_PORT = Number(process.env.E2E_TARGET_PORT ?? 31999)
export const TARGET = `http://127.0.0.1:${TARGET_PORT}`
