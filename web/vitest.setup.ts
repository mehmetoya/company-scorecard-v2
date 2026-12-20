import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterAll, afterEach, beforeAll, beforeEach, vi } from 'vitest'
import { clearSession } from './src/api/client'
import { backend } from './src/test/handlers'
import { server } from './src/test/server'

// Determinism (docs/testing.md): motion off, fixed clock (Date only), time zone fixed in vite.config.ts.
Object.defineProperty(window, 'matchMedia', {
  writable: true,
  value: (query: string) => ({
    matches: query.includes('prefers-reduced-motion'),
    media: query,
    onchange: null,
    addEventListener: () => {},
    removeEventListener: () => {},
    addListener: () => {},
    removeListener: () => {},
    dispatchEvent: () => false,
  }),
})

beforeAll(() => server.listen({ onUnhandledFrame: 'error' }))
beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date('2026-12-20T09:00:00Z'))
})
afterEach(() => {
  cleanup()
  server.resetHandlers()
  backend.reset()
  clearSession()
  localStorage.clear()
  vi.useRealTimers()
})
afterAll(() => server.close())
