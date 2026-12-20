import { HttpResponse, http } from 'msw'
import {
  RateLimitedError,
  SessionExpiredError,
  apiGet,
  login,
  logout,
  setSessionExpiredHandler,
  signedOutOnThisDevice,
} from './client'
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

test('spec 0002 AC-7: a failed sign-out reports it and keeps "signed out on this device"', async () => {
  await login('selim@boreas.test', PASSWORD)
  backend.logoutFails = true

  expect(await logout()).toBe(false)
  expect(signedOutOnThisDevice()).toBe(true)

  backend.logoutFails = false
  await login('selim@boreas.test', PASSWORD)
  expect(signedOutOnThisDevice()).toBe(false)
  expect(await logout()).toBe(true)
  expect(signedOutOnThisDevice()).toBe(false)
})

test("spec 0002 AC-6: a 429 carries the server's wait in seconds", async () => {
  backend.retryAfter = 42

  await expect(login('selim@boreas.test', PASSWORD)).rejects.toEqual(new RateLimitedError(42))
  await expect(login('selim@boreas.test', PASSWORD)).rejects.toMatchObject({
    retryAfterSeconds: 42,
  })
})

test('review M-1: after a sign-out on this device a 401 does not renew the session', async () => {
  await login('selim@boreas.test', PASSWORD)
  backend.validToken = 'rotated-on-server'
  localStorage.setItem('sk_signed_out', '1') // another tab's failed sign-out
  let ended = false
  setSessionExpiredHandler(() => {
    ended = true
  })

  await expect(apiGet('/api/scorecard')).rejects.toBeInstanceOf(SessionExpiredError)
  expect(backend.calls).not.toContain('refresh')
  expect(ended).toBe(true)
})
