import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

// A worktree brings its own ports from its .env (docs/git.md, Two jobs at once); without them the
// defaults hold. An own port is strict: when it is taken, vite stops instead of moving to another.
const apiUrl = `http://localhost:${process.env.API_PORT || '5080'}`
const webPort = process.env.WEB_PORT

export default defineConfig({
  plugins: [react()],
  server: {
    port: Number(webPort || '5173'),
    strictPort: Boolean(webPort),
    // Same origin for the API so the refresh cookie (SameSite=Strict) travels.
    // /public is the customer page's API (spec 0009).
    proxy: { '/api': apiUrl, '/public': apiUrl },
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
