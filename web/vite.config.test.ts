import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { afterEach, describe, expect, it, vi } from 'vitest'

// Two worktrees run the app at the same time (docs/git.md, Two jobs at once). Each test sets or
// removes the variables itself, so a shell that has exported .env gives the same result.
async function serverWith(env: { API_PORT?: string; WEB_PORT?: string }) {
  vi.stubEnv('API_PORT', env.API_PORT)
  vi.stubEnv('WEB_PORT', env.WEB_PORT)
  vi.resetModules()
  const { default: config } = await import('./vite.config.ts')
  return config.server
}

afterEach(() => {
  vi.unstubAllEnvs()
})

describe('development ports', () => {
  it('server_NoVariables_KeepsTheDefaultPorts', async () => {
    const server = await serverWith({})

    expect(server?.proxy).toEqual({
      '/api': 'http://localhost:5080',
      '/public': 'http://localhost:5080',
    })
    expect(server?.port).toBe(5173)
    expect(server?.strictPort).toBe(false)
  })

  it('server_OwnPorts_UsesThemAndNeverMovesToAnotherPort', async () => {
    const server = await serverWith({ API_PORT: '5081', WEB_PORT: '5174' })

    expect(server?.proxy).toEqual({
      '/api': 'http://localhost:5081',
      '/public': 'http://localhost:5081',
    })
    expect(server?.port).toBe(5174)
    expect(server?.strictPort).toBe(true)
  })

  it('compose_PostgresPort_IsOverridableLocalAndDefaultsTo5432', () => {
    const compose = readFileSync(join(import.meta.dirname, '../compose.yml'), 'utf8')

    expect(compose).toContain('- "127.0.0.1:${POSTGRES_PORT:-5432}:5432"')
  })
})
