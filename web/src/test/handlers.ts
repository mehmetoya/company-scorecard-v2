import { HttpResponse, http } from 'msw'
import type { Me, Role, ScorecardSummary } from '../api/types'

export const PASSWORD = 'dogru-parola'
export const TRACE_ID = '4bf92f3577b34da6a3ce929d0e0e4736'

export const people: Record<string, Me> = {
  'selim@boreas.test': {
    userId: 'u-1',
    displayName: 'Selim Boreas',
    role: 'Owner',
    organizationName: 'Boreas Mühendislik A.Ş.',
  },
  'deniz@boreas.test': {
    userId: 'u-4',
    displayName: 'Deniz Ak',
    role: 'Viewer',
    organizationName: 'Boreas Mühendislik A.Ş.',
  },
  'asli@boreas.test': {
    userId: 'u-2',
    displayName: 'Aslı Demir',
    role: 'Sales',
    organizationName: 'Boreas Mühendislik A.Ş.',
  },
  'murat@boreas.test': {
    userId: 'u-3',
    displayName: 'Murat Kaya',
    role: 'Finance',
    organizationName: 'Boreas Mühendislik A.Ş.',
  },
}

export function emailFor(role: Role): string {
  const entry = Object.entries(people).find(([, me]) => me.role === role)
  if (!entry) throw new Error(`no test user for ${role}`)
  return entry[0]
}

/** A tiny stand-in for the API: one signed-in user per cookie, tokens per sign-in. */
export const backend = {
  signedIn: null as Me | null,
  cookie: false,
  validToken: null as string | null,
  calls: [] as string[],
  /** Spec 0002: failed attempts per e-mail (locks at 5, known or not), a rate limit, a failing logout. */
  failures: {} as Record<string, number>,
  retryAfter: null as number | null,
  logoutFails: false,
  reset() {
    this.signedIn = null
    this.cookie = false
    this.validToken = null
    this.calls = []
    this.failures = {}
    this.retryAfter = null
    this.logoutFails = false
  },
}

let tokenSeq = 0
const issue = () => {
  backend.validToken = `token-${++tokenSeq}`
  return HttpResponse.json({ accessToken: backend.validToken, expiresAt: '2026-12-20T09:15:00Z' })
}

const unauthorized = (code = 'unauthorized') =>
  HttpResponse.json({ status: 401, code, traceId: TRACE_ID }, { status: 401 })

const authorized = (request: Request) =>
  request.headers.get('Authorization') === `Bearer ${backend.validToken}` &&
  backend.validToken !== null

export const emptyScorecard: ScorecardSummary = {
  organizationName: 'Boreas Mühendislik A.Ş.',
  quarterLabel: '2026 Q4',
  month: '2026-12',
  quarterTarget: null,
  quarterActual: '0.00',
  openPipeline: '0.00',
  openQuoteCount: 0,
  monthIncome: '0.00',
  monthExpense: '0.00',
  monthNet: '0.00',
  overdue: '0.00',
  overdueCount: 0,
  lastSixMonths: ['2026-07', '2026-08', '2026-09', '2026-10', '2026-11', '2026-12'].map(
    (period) => ({ period, target: null, actual: '0.00' }),
  ),
  overdueItems: [],
  expenseBreakdown: [],
}

export const handlers = [
  http.post('*/api/auth/login', async ({ request }) => {
    backend.calls.push('login')
    const body = (await request.json()) as { email: string; password: string }
    if (backend.retryAfter !== null)
      return HttpResponse.json(
        { status: 429, code: 'rate_limited', traceId: TRACE_ID },
        { status: 429, headers: { 'Retry-After': String(backend.retryAfter) } },
      )
    const email = body.email.trim().toLowerCase()
    if ((backend.failures[email] ?? 0) >= 5)
      return HttpResponse.json(
        {
          status: 401,
          code: 'account_locked',
          detail: 'Çok fazla hatalı deneme. 15 dakika sonra tekrar deneyin.',
          traceId: TRACE_ID,
        },
        { status: 401 },
      )
    const me = people[email]
    if (!me || body.password !== PASSWORD) {
      backend.failures[email] = (backend.failures[email] ?? 0) + 1
      return unauthorized('invalid_credentials')
    }
    backend.failures[email] = 0
    backend.signedIn = me
    backend.cookie = true
    return issue()
  }),
  http.post('*/api/auth/refresh', () => {
    backend.calls.push('refresh')
    if (!backend.cookie || !backend.signedIn) return unauthorized('session_expired')
    return issue()
  }),
  http.post('*/api/auth/logout', () => {
    backend.calls.push('logout')
    if (backend.logoutFails)
      return HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 })
    backend.cookie = false
    backend.validToken = null
    return new HttpResponse(null, { status: 204 })
  }),
  http.get('*/api/me', ({ request }) => {
    backend.calls.push('me')
    return authorized(request) && backend.signedIn
      ? HttpResponse.json(backend.signedIn)
      : unauthorized()
  }),
  http.get('*/api/scorecard', ({ request }) => {
    backend.calls.push('scorecard')
    return authorized(request) ? HttpResponse.json(emptyScorecard) : unauthorized()
  }),
]
