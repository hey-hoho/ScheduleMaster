import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vitest/config'

// The master that npm run dev talks to
const master = process.env.SM_MASTER ?? 'http://localhost:30000'

export default defineConfig({
  plugins: [vue()],
  server: {
    port: 5173,
    proxy: { '/console-api': { target: master, changeOrigin: false } },
  },
  build: { chunkSizeWarningLimit: 700 },
  test: { include: ['src/**/*.test.ts'] },
})
