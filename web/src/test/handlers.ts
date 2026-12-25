import { HttpResponse, http } from 'msw'
import type {
  Assignee,
  Customer,
  Me,
  QuoteDetail,
  QuoteRow,
  QuoteStatus,
  Role,
  ScorecardSummary,
  UserAccount,
  UserLink,
  WinRate,
} from '../api/types'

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
  /** Spec 0003: the organization's customers and quotes (a fresh copy per test). */
  customers: [] as Customer[],
  quotes: [] as QuoteDetail[],
  /** Spec 0010: the organization's users, and the user each open link's key belongs to. */
  users: [] as UserAccount[],
  links: {} as Record<string, string>,
  reset() {
    this.users = sampleUsers()
    this.links = {}
    this.customers = sampleCustomers()
    this.quotes = sampleQuotes()
    this.signedIn = null
    this.cookie = false
    this.validToken = null
    this.calls = []
    this.failures = {}
    this.retryAfter = null
    this.logoutFails = false
  },
}

const revision = (
  number: number,
  amount: string,
  validUntil: string,
  sentAt: string | null,
  scopeNote: string | null = null,
) => ({
  number,
  amount,
  validUntil,
  scopeNote,
  createdAt: sentAt ?? '2026-12-18T07:00:00Z',
  sentAt,
})

/** Spec 0010: the people above, one waiting invitation and one closed user. */
export function sampleUsers(): UserAccount[] {
  const user = (id: string, displayName: string, email: string, role: Role): UserAccount => ({
    id,
    displayName,
    email,
    role,
    status: 'Active',
    linkExpiresAt: null,
    linkExpired: false,
  })
  return [
    user('u-2', 'Aslı Demir', 'asli@boreas.test', 'Sales'),
    { ...user('u-6', 'Can Toprak', 'can.toprak@boreas.test', 'Sales'), status: 'Closed' },
    {
      ...user('u-5', 'Mert Ilgaz', 'mert@boreas.test', 'Viewer'),
      status: 'Invited',
      linkExpiresAt: '2026-12-25T09:00:00Z',
    },
    user('u-3', 'Murat Kaya', 'murat@boreas.test', 'Finance'),
    user('u-1', 'Selim Boreas', 'selim@boreas.test', 'Owner'),
  ]
}

export function sampleCustomers(): Customer[] {
  return [
    {
      id: 'c-1',
      title: 'Vega Lojistik',
      contactName: 'Ece Yılmaz',
      email: 'ece@vega.test',
      phone: null,
      openQuoteCount: 1,
    },
    {
      id: 'c-2',
      title: 'Doruk Gıda',
      contactName: null,
      email: null,
      phone: null,
      openQuoteCount: 1,
    },
    {
      id: 'c-3',
      title: 'Atlas Tekstil',
      contactName: null,
      email: null,
      phone: null,
      openQuoteCount: 1,
    },
  ]
}

export function sampleQuotes(): QuoteDetail[] {
  const base = { lossReason: null, wonAmount: null, expired: false, version: 1 }
  return [
    {
      ...base,
      id: 'q-1',
      number: 'TKF-2026-001',
      title: 'Depo Otomasyon',
      customerId: 'c-1',
      customerTitle: 'Vega Lojistik',
      responsibleUserId: 'u-2',
      responsibleName: 'Aslı Demir',
      status: 'InRevision',
      ageDays: 38,
      revisions: [
        revision(0, '450000.00', '2026-12-31', '2026-11-12T08:00:00Z', 'Konveyör ve WMS'),
        revision(1, '395000.00', '2027-01-15', null, 'İndirimli'),
      ],
    },
    {
      ...base,
      id: 'q-2',
      number: 'TKF-2026-002',
      title: 'Hat Modernizasyonu',
      customerId: 'c-2',
      customerTitle: 'Doruk Gıda',
      responsibleUserId: 'u-1',
      responsibleName: 'Selim Boreas',
      status: 'Sent',
      ageDays: 21,
      expired: true,
      revisions: [revision(0, '1250000.00', '2026-12-15', '2026-11-29T08:00:00Z')],
    },
    {
      ...base,
      id: 'q-3',
      number: 'TKF-2026-003',
      title: 'Enerji İzleme',
      customerId: 'c-3',
      customerTitle: 'Atlas Tekstil',
      responsibleUserId: 'u-2',
      responsibleName: 'Aslı Demir',
      status: 'Lost',
      lossReason: 'Price',
      ageDays: null,
      revisions: [revision(0, '180000.00', '2026-12-01', '2026-10-20T08:00:00Z')],
    },
    {
      ...base,
      id: 'q-4',
      number: 'TKF-2026-004',
      title: 'Saha Veri Toplama',
      customerId: 'c-3',
      customerTitle: 'Atlas Tekstil',
      responsibleUserId: 'u-2',
      responsibleName: 'Aslı Demir',
      status: 'Draft',
      ageDays: null,
      revisions: [revision(0, '210000.00', '2027-01-31', null)],
    },
  ]
}

const openStatuses: QuoteStatus[] = ['Draft', 'Sent', 'InRevision']
const fold = (text: string) => text.trim().toLocaleLowerCase('tr-TR')

export function rowOf(q: QuoteDetail): QuoteRow {
  const current = q.revisions.at(-1) ?? q.revisions[0]
  return {
    id: q.id,
    number: q.number,
    revision: current?.number ?? 0,
    title: q.title,
    customerId: q.customerId,
    customerTitle: q.customerTitle,
    responsibleUserId: q.responsibleUserId,
    responsibleName: q.responsibleName,
    amount: current?.amount ?? '0.00',
    status: q.status,
    lossReason: q.lossReason,
    ageDays: q.ageDays,
    expired: q.expired,
    version: q.version,
  }
}

const sum = (amounts: string[]) =>
  `${amounts.reduce((total, a) => total + Number.parseInt(a.split('.')[0] ?? '0', 10), 0)}.00`

const notFound = () =>
  HttpResponse.json({ status: 404, code: 'not_found', traceId: TRACE_ID }, { status: 404 })

const forbidden = () =>
  HttpResponse.json({ status: 403, code: 'forbidden', traceId: TRACE_ID }, { status: 403 })

const changed = () =>
  HttpResponse.json(
    {
      status: 409,
      code: 'quote_changed',
      detail: 'Teklif bu arada değişti; sayfayı yenileyip tekrar deneyin.',
      traceId: TRACE_ID,
    },
    { status: 409 },
  )

const fieldErrors = (errors: Record<string, string[]>) =>
  HttpResponse.json({ status: 400, errors, traceId: TRACE_ID }, { status: 400 })

/** The quotes the signed-in user may see (spec 0003, R-7: Sales sees only its own). */
const visible = () =>
  backend.quotes.filter(
    (q) => backend.signedIn?.role !== 'Sales' || q.responsibleUserId === backend.signedIn.userId,
  )

/** Spec 0004: the organization's Owner and Sales users; "Can Toprak" is a second Sales user. */
export const assignees: Assignee[] = [
  { id: 'u-2', name: 'Aslı Demir', role: 'Sales' },
  { id: 'u-5', name: 'Can Toprak', role: 'Sales' },
  { id: 'u-1', name: 'Selim Boreas', role: 'Owner' },
]

/** The server's count over what the user may see (every sample quote closed within 12 months). */
const winRateOf = (quotes: QuoteDetail[]): WinRate => {
  const count = (status: QuoteStatus) => quotes.filter((q) => q.status === status)
  const won = count('Won').length
  const lost = count('Lost')
  const abandoned = count('Abandoned').filter((q) => q.revisions[0]?.sentAt).length
  const decided = won + lost.length + abandoned
  return {
    won,
    lost: lost.length,
    abandoned,
    decided,
    percent: decided === 0 ? null : Math.round((won * 100) / decided),
    lossReasons: (['Price', 'Competitor', 'Timing', 'Other'] as const).map((reason) => ({
      reason,
      count: lost.filter((q) => q.lossReason === reason).length,
    })),
  }
}

const canWrite = () => backend.signedIn?.role === 'Owner' || backend.signedIn?.role === 'Sales'

/** The server's own date check: the fixed test clock's day in Istanbul is 2026-12-20. */
const beforeToday = (date: string) => date < '2026-12-20'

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

// Spec 0010
const conflict = (code: string, detail: string) =>
  HttpResponse.json({ status: 409, code, detail, traceId: TRACE_ID }, { status: 409 })
const lastOwner = (user: UserAccount) =>
  user.role === 'Owner' &&
  user.status === 'Active' &&
  backend.users.filter((u) => u.role === 'Owner' && u.status === 'Active').length === 1
const lastOwnerAnswer = () =>
  conflict(
    'last_owner',
    'Kurumda en az bir etkin Sahip kalmalı. Önce başka bir kullanıcıya Sahip rolü verin.',
  )
/** A new link replaces the user's earlier one. */
const linkFor = (user: UserAccount): UserLink => {
  const key = `anahtar-${user.id}-${backend.calls.length}`
  backend.links = Object.fromEntries(
    Object.entries(backend.links).filter(([, id]) => id !== user.id),
  )
  backend.links[key] = user.id
  const hours = user.status === 'Invited' ? 7 * 24 : 24
  const expiresAt = new Date(Date.now() + hours * 3_600_000).toISOString()
  if (user.status === 'Invited') user.linkExpiresAt = expiresAt
  return { user, key, expiresAt }
}
const linkedUser = (key: string) => backend.users.find((u) => u.id === backend.links[key])
const linkInvalid = () =>
  HttpResponse.json(
    {
      status: 404,
      code: 'link_invalid',
      detail: 'Bağlantı geçersiz ya da süresi dolmuş.',
      traceId: TRACE_ID,
    },
    { status: 404 },
  )
const tooMany = () =>
  HttpResponse.json(
    { status: 429, code: 'rate_limited', traceId: TRACE_ID },
    { status: 429, headers: { 'Retry-After': String(backend.retryAfter) } },
  )

const userHandlers = [
  http.get('*/api/users', ({ request }) => {
    if (!authorized(request)) return unauthorized()
    return backend.signedIn?.role === 'Owner' ? HttpResponse.json(backend.users) : forbidden()
  }),
  http.post('*/api/users', async ({ request }) => {
    if (!authorized(request)) return unauthorized()
    const body = (await request.json()) as { displayName: string; email: string; role: Role }
    backend.calls.push(`invite ${JSON.stringify(body)}`)
    const email = body.email.toLowerCase()
    // "kuzey.test" stands for an e-mail another organization has.
    if (email.endsWith('@kuzey.test') || backend.users.some((u) => u.email === email))
      return conflict('email_unavailable', 'Bu e-posta kullanılamıyor.')
    const user: UserAccount = {
      id: `u-${backend.users.length + 10}`,
      displayName: body.displayName,
      email,
      role: body.role,
      status: 'Invited',
      linkExpiresAt: null,
      linkExpired: false,
    }
    backend.users.push(user)
    return HttpResponse.json(linkFor(user), { status: 201 })
  }),
  http.put('*/api/users/:id/role', async ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    const { role } = (await request.json()) as { role: Role }
    backend.calls.push(`role ${String(params.id)} ${role}`)
    const user = backend.users.find((u) => u.id === params.id)
    if (!user) return notFound()
    if (role !== user.role && lastOwner(user)) return lastOwnerAnswer()
    user.role = role
    return HttpResponse.json(user)
  }),
  http.post('*/api/users/:id/:action', ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    backend.calls.push(`${String(params.action)} ${String(params.id)}`)
    const user = backend.users.find((u) => u.id === params.id)
    if (!user) return notFound()
    if (params.action === 'close') {
      if (lastOwner(user)) return lastOwnerAnswer()
      user.status = 'Closed'
      return HttpResponse.json(user)
    }
    if (params.action === 'reopen') {
      user.status = 'Active'
      return HttpResponse.json(user)
    }
    return HttpResponse.json(linkFor(user))
  }),
  http.post('*/api/auth/link', async ({ request }) => {
    const { key } = (await request.json()) as { key: string }
    backend.calls.push(`open-link ${key}`)
    if (backend.retryAfter !== null) return tooMany()
    const user = linkedUser(key)
    if (!user) return linkInvalid()
    return HttpResponse.json({
      purpose: user.status === 'Invited' ? 'Invitation' : 'PasswordReset',
      email: user.email,
      organizationName: 'Boreas Mühendislik A.Ş.',
      invitedBy: 'Selim Boreas',
      role: user.role,
    })
  }),
  http.post('*/api/auth/password', async ({ request }) => {
    const { key, password } = (await request.json()) as { key: string; password: string }
    backend.calls.push(`set-password ${key} ${password}`)
    if (backend.retryAfter !== null) return tooMany()
    const user = linkedUser(key)
    if (!user) return linkInvalid()
    backend.links = {}
    user.status = 'Active'
    return new HttpResponse(null, { status: 204 })
  }),
]

export const handlers = [
  ...userHandlers,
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
  http.get('*/api/quotes', ({ request }) => {
    if (!authorized(request)) return unauthorized()
    backend.calls.push(`quotes${new URL(request.url).search}`)
    const params = new URL(request.url).searchParams
    const status = params.get('status') ?? 'all'
    const responsible = params.get('responsible')
    const search = fold(params.get('q') ?? '')
    const mine = visible()
    const open = mine.filter((q) => openStatuses.includes(q.status))
    const items = mine
      .filter((q) =>
        status === 'open'
          ? openStatuses.includes(q.status)
          : status === 'closed'
            ? !openStatuses.includes(q.status)
            : true,
      )
      .filter((q) => !responsible || q.responsibleUserId === responsible)
      .filter(
        (q) =>
          !search ||
          [q.number, q.title, q.customerTitle].some((text) => fold(text).includes(search)),
      )
      .map(rowOf)
    const responsibles = [...new Map(mine.map((q) => [q.responsibleUserId, q])).values()].map(
      (q) => ({ id: q.responsibleUserId, name: q.responsibleName }),
    )
    return HttpResponse.json({
      summary: { openCount: open.length, openTotal: sum(open.map((q) => rowOf(q).amount)) },
      winRate: winRateOf(mine),
      items,
      responsibles,
    })
  }),
  http.get('*/api/quotes/assignees', ({ request }) => {
    if (!authorized(request)) return unauthorized()
    backend.calls.push('assignees')
    return backend.signedIn?.role === 'Owner' ? HttpResponse.json(assignees) : forbidden()
  }),
  http.post('*/api/quotes/:id/assign', async ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    if (backend.signedIn?.role !== 'Owner') return forbidden()
    const quote = visible().find((q) => q.id === params.id)
    if (!quote) return notFound()
    const body = (await request.json()) as { version: number; userId: string }
    backend.calls.push(`assign ${JSON.stringify(body)}`)
    if (body.version !== quote.version) return changed()
    const target = assignees.find((a) => a.id === body.userId)
    if (!target)
      return fieldErrors({
        userId: ['Teklif yalnız kurumunuzdaki bir Sahip ya da Satış kullanıcısına devredilebilir.'],
      })
    quote.responsibleUserId = target.id
    quote.responsibleName = target.name
    quote.version += 1
    return HttpResponse.json(quote)
  }),
  http.get('*/api/quotes/:id', ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    const quote = visible().find((q) => q.id === params.id)
    return quote ? HttpResponse.json(quote) : notFound()
  }),
  http.post('*/api/quotes', async ({ request }) => {
    if (!authorized(request)) return unauthorized()
    if (!canWrite()) return forbidden()
    const body = (await request.json()) as {
      customerId: string
      title: string
      amount: string
      validUntil: string
      scopeNote: string | null
    }
    backend.calls.push(`create ${JSON.stringify(body)}`)
    if (beforeToday(body.validUntil))
      return fieldErrors({ validUntil: ['Geçerlilik tarihi bugünden önce olamaz.'] })
    const customer = backend.customers.find((c) => c.id === body.customerId)
    if (!customer) return notFound()
    const quote: QuoteDetail = {
      id: `q-${backend.quotes.length + 1}`,
      number: `TKF-2026-${String(backend.quotes.length + 1).padStart(3, '0')}`,
      title: body.title,
      customerId: customer.id,
      customerTitle: customer.title,
      responsibleUserId: backend.signedIn?.userId ?? '',
      responsibleName: backend.signedIn?.displayName ?? '',
      status: 'Draft',
      lossReason: null,
      wonAmount: null,
      ageDays: null,
      expired: false,
      version: 1,
      revisions: [revision(0, `${body.amount}.00`, body.validUntil, null, body.scopeNote)],
    }
    backend.quotes.push(quote)
    return HttpResponse.json(quote)
  }),
  http.put('*/api/quotes/:id', async ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    const quote = visible().find((q) => q.id === params.id)
    if (!quote) return notFound()
    const body = (await request.json()) as {
      version: number
      customerId: string
      title: string
      amount: string
      validUntil: string
      scopeNote: string | null
    }
    backend.calls.push(`draft-edit ${JSON.stringify(body)}`)
    if (body.version !== quote.version) return changed()
    const customer = backend.customers.find((c) => c.id === body.customerId)
    if (!customer) return notFound()
    Object.assign(quote, {
      title: body.title,
      customerId: customer.id,
      customerTitle: customer.title,
      version: quote.version + 1,
      revisions: [revision(0, `${body.amount}.00`, body.validUntil, null, body.scopeNote)],
    })
    return HttpResponse.json(quote)
  }),
  http.post('*/api/quotes/:id/revisions', async ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    const quote = visible().find((q) => q.id === params.id)
    if (!quote) return notFound()
    const body = (await request.json()) as {
      version: number
      amount: string
      validUntil: string
      scopeNote: string | null
    }
    backend.calls.push(`revision ${JSON.stringify(body)}`)
    if (body.version !== quote.version) return changed()
    if (beforeToday(body.validUntil))
      return fieldErrors({ validUntil: ['Geçerlilik tarihi bugünden önce olamaz.'] })
    quote.revisions.push(
      revision(quote.revisions.length, `${body.amount}.00`, body.validUntil, null, body.scopeNote),
    )
    quote.status = 'InRevision'
    quote.version += 1
    return HttpResponse.json(quote)
  }),
  http.put('*/api/quotes/:id/revisions/current', async ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    const quote = visible().find((q) => q.id === params.id)
    if (!quote) return notFound()
    const body = (await request.json()) as {
      version: number
      amount: string
      validUntil: string
      scopeNote: string | null
    }
    backend.calls.push(`revision-edit ${JSON.stringify(body)}`)
    if (body.version !== quote.version) return changed()
    const last = quote.revisions.length - 1
    quote.revisions[last] = revision(
      last,
      `${body.amount}.00`,
      body.validUntil,
      null,
      body.scopeNote,
    )
    quote.version += 1
    return HttpResponse.json(quote)
  }),
  http.post('*/api/quotes/:id/close', async ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    const quote = visible().find((q) => q.id === params.id)
    if (!quote) return notFound()
    const body = (await request.json()) as {
      version: number
      outcome: 'Won' | 'Lost' | 'Abandoned'
      lossReason: QuoteDetail['lossReason']
    }
    backend.calls.push(`close ${JSON.stringify(body)}`)
    if (body.version !== quote.version) return changed()
    quote.status = body.outcome
    quote.lossReason = body.lossReason
    quote.wonAmount = body.outcome === 'Won' ? (quote.revisions.at(-1)?.amount ?? null) : null
    quote.ageDays = null
    quote.expired = false
    quote.version += 1
    return HttpResponse.json(quote)
  }),
  http.post('*/api/quotes/:id/send', async ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    const quote = visible().find((q) => q.id === params.id)
    if (!quote) return notFound()
    const body = (await request.json()) as { version: number }
    if (body.version !== quote.version) return changed()
    const last = quote.revisions.at(-1)
    if (last) last.sentAt = '2026-12-20T09:00:00Z'
    quote.status = 'Sent'
    quote.ageDays ??= 0
    quote.version += 1
    return HttpResponse.json(quote)
  }),
  http.get('*/api/customers', ({ request }) => {
    if (!authorized(request)) return unauthorized()
    return HttpResponse.json(backend.customers)
  }),
  http.post('*/api/customers', async ({ request }) => {
    if (!authorized(request)) return unauthorized()
    if (!canWrite()) return forbidden()
    const body = (await request.json()) as Omit<Customer, 'id' | 'openQuoteCount'>
    backend.calls.push(`customer ${JSON.stringify(body)}`)
    if (backend.customers.some((c) => fold(c.title) === fold(body.title)))
      return HttpResponse.json(
        {
          status: 409,
          code: 'customer_title_taken',
          detail: 'Bu unvanla bir müşteri zaten var.',
          traceId: TRACE_ID,
        },
        { status: 409 },
      )
    const customer: Customer = {
      ...body,
      id: `c-${backend.customers.length + 1}`,
      openQuoteCount: 0,
    }
    backend.customers.push(customer)
    return HttpResponse.json(customer)
  }),
  http.put('*/api/customers/:id', async ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    if (!canWrite()) return forbidden()
    const customer = backend.customers.find((c) => c.id === params.id)
    if (!customer) return notFound()
    const body = (await request.json()) as Omit<Customer, 'id' | 'openQuoteCount'>
    backend.calls.push(`customer-edit ${JSON.stringify(body)}`)
    Object.assign(customer, body)
    return HttpResponse.json(customer)
  }),
]

backend.reset()
