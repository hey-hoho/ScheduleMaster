import { defineConfig } from '@playwright/test'

// The tests need a running master with two workers, worker1 and worker2, on a database made for testing:
// they create and delete tasks, nodes and users, change settings and clear logs. See e2e/README.md.
export default defineConfig({
  testDir: 'e2e',
  outputDir: process.env.E2E_OUTPUT ?? 'test-results',
  globalSetup: './e2e/setup.ts',
  // All tests share one master
  workers: 1,
  fullyParallel: false,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  reporter: [['list']],
  use: {
    baseURL: process.env.E2E_URL ?? 'http://127.0.0.1:30000',
    // An installed browser, so that nothing has to be downloaded
    channel: process.env.E2E_CHANNEL ?? 'msedge',
    viewport: { width: 1440, height: 900 },
    locale: 'zh-CN',
    trace: 'retain-on-failure',
    actionTimeout: 10_000,
  },
})
