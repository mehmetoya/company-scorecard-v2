import { HttpResponse, http } from 'msw'
import {
  RateLimitedError,
  SessionExpiredError,
  apiDownload,
  apiGet,
  apiSendFile,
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

function blockStorage() {
  const blocked = () => {
    throw new DOMException('blocked', 'SecurityError')
  }
  vi.spyOn(Storage.prototype, 'getItem').mockImplementation(blocked)
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(blocked)
  vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(blocked)
  onTestFinished(() => {
    vi.restoreAllMocks()
  })
}

test('spec 0011 AC-4: with storage blocked the session in this tab is still renewed', async () => {
  blockStorage()
  await login('selim@boreas.test', PASSWORD)
  backend.validToken = 'rotated-on-server' // 15 minutes later

  const summary = await apiGet<{ quarterLabel: string }>('/api/scorecard')

  expect(summary.quarterLabel).toBe('2026 Q4')
  expect(backend.calls.filter((c) => c === 'refresh')).toHaveLength(1)
})

test('spec 0011 AC-4: with storage blocked a failed sign-out still ends the session in this tab', async () => {
  blockStorage()
  await login('selim@boreas.test', PASSWORD)
  backend.logoutFails = true

  expect(await logout()).toBe(false)

  expect(signedOutOnThisDevice()).toBe(true)
  await expect(apiGet('/api/scorecard')).rejects.toBeInstanceOf(SessionExpiredError)
  expect(backend.calls).not.toContain('refresh')
})

test('spec 0011 AC-4: with storage blocked a new page load still counts as signed out', async () => {
  blockStorage()
  await login('selim@boreas.test', PASSWORD)
  expect(signedOutOnThisDevice()).toBe(false)

  vi.resetModules()
  const reloaded = await import('./client')

  expect(reloaded.signedOutOnThisDevice()).toBe(true)
})

test('spec 0012: a file is sent as it is, again after a renewal, and a file is downloaded', async () => {
  const sent: string[] = []
  server.use(
    http.post('*/api/import/customers', async ({ request }) => {
      if (request.headers.get('Authorization') !== `Bearer ${backend.validToken}`)
        return HttpResponse.json({ status: 401 }, { status: 401 })
      sent.push(`${request.headers.get('Content-Type')} ${await request.text()}`)
      return HttpResponse.json({ saved: true })
    }),
    http.get(
      '*/api/import/customers/template',
      () => new HttpResponse('şablon', { headers: { 'Content-Type': 'application/test' } }),
    ),
  )
  await login('selim@boreas.test', PASSWORD)
  backend.validToken = 'rotated-on-server'

  const file = new TextEncoder().encode('dosya').buffer
  expect(await apiSendFile('/api/import/customers', file, 'application/test')).toEqual({
    saved: true,
  })
  expect(sent).toEqual(['application/test dosya'])
  expect(await (await apiDownload('/api/import/customers/template')).text()).toBe('şablon')
})
