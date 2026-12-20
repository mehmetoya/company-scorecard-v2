import { HttpResponse, http } from 'msw'
import { SessionExpiredError, apiGet, login, setSessionExpiredHandler } from './client'
import { PASSWORD, backend } from '../test/handlers'
import { server } from '../test/server'

test('AC-7: an expired access token is renewed silently and the request succeeds', async () => {
  await login('selim@boreas.test', PASSWORD)
  backend.validToken = 'rotated-on-server' // the token in memory no longer passes: as after 15 min

  const summary = await apiGet<{ quarterLabel: string }>('/api/scorecard')

  expect(summary.quarterLabel).toBe('2026 Q4')
  expect(backend.calls.filter((c) => c === 'refresh')).toHaveLength(1)
})

test('AC-7: concurrent 401s share one refresh', async () => {
  await login('selim@boreas.test', PASSWORD)
  backend.validToken = 'rotated-on-server'

  await Promise.all([apiGet('/api/scorecard'), apiGet('/api/me')])

  expect(backend.calls.filter((c) => c === 'refresh')).toHaveLength(1)
})

test('AC-7: when renewal fails the session ends (S-3)', async () => {
  const expired = vi.fn()
  setSessionExpiredHandler(expired)
  await login('selim@boreas.test', PASSWORD)
  backend.validToken = 'rotated-on-server'
  backend.cookie = false // refresh cookie gone: 14 days passed or signed out elsewhere

  await expect(apiGet('/api/scorecard')).rejects.toBeInstanceOf(SessionExpiredError)
  expect(expired).toHaveBeenCalledOnce()
})

test('a server error carries its traceId', async () => {
  server.use(
    http.get('*/api/scorecard', () =>
      HttpResponse.json({ status: 500, traceId: 'abc123' }, { status: 500 }),
    ),
  )
  await login('selim@boreas.test', PASSWORD)

  await expect(apiGet('/api/scorecard')).rejects.toMatchObject({ status: 500, traceId: 'abc123' })
})
