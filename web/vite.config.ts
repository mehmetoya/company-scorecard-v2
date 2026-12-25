import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

export default defineConfig({
  plugins: [react()],
  server: {
    // Same origin for the API so the refresh cookie (SameSite=Strict) travels.
    // /public is the customer page's API (spec 0009).
    proxy: { '/api': 'http://localhost:5080', '/public': 'http://localhost:5080' },
  },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./vitest.setup.ts'],
    // resource hygiene: one forked worker, torn down after the run; never watch mode
    pool: 'forks',
    maxWorkers: 1,
    env: { TZ: 'Europe/Istanbul' },
  },
})
