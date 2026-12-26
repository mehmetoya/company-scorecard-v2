import { HttpResponse, http } from 'msw'
import type {
  Assignee,
  CollectionItem,
  Customer,
  ExpenseCategory,
  ExpenseDetail,
  ExpenseInput,
  JobDetail,
  JobLine,
  JobRow,
  Me,
  OpenableQuote,
  PlanLine,
  ProjectionSummary,
  QuoteDetail,
  QuoteRow,
  QuoteStatus,
  RevenuePlanInput,
  Role,
  ScorecardSummary,
  TargetHistoryItem,
  TargetYear,
  TargetsInput,
  UserAccount,
  UserLink,
  WinRate,
} from '../api/types'
import type { PublicQuote } from '../public/publicApi'
import { fromKurus, splitKurus, toKurus } from '../lib/money'
import { addMonths, periodRange } from '../lib/period'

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
  'kerem@kuzey.test': {
    userId: 'u-9',
    displayName: 'Kerem Kuzey',
    role: 'Owner',
    organizationName: 'Kuzey Enerji A.Ş.',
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
  /** Spec 0005: the organization's jobs, and the won quotes without one. */
  jobs: [] as JobDetail[],
  openableQuotes: [] as OpenableQuote[],
  /** Spec 0007: stored targets per fiscal year (January start); a year without an entry has none. */
  targets: {} as Record<number, StoredTargets>,
  /** Spec 0008: the organization's expenses and categories. */
  expenses: [] as ExpenseDetail[],
  categories: [] as ExpenseCategory[],
  /** Spec 0010: the organization's users, and the user each open link's key belongs to. */
  users: [] as UserAccount[],
  links: {} as Record<string, string>,
  /** Spec 0009: what the customer's link opens, and a limit on the public page. */
  publicQuote: null as PublicQuote | null,
  publicRetryAfter: null as number | null,
  reset() {
    this.users = sampleUsers()
    this.links = {}
    this.publicQuote = null
    this.publicRetryAfter = null
    this.targets = {}
    this.expenses = sampleExpenses()
    this.categories = sampleCategories()
    this.customers = sampleCustomers()
    this.quotes = sampleQuotes()
    this.jobs = sampleJobs()
    this.openableQuotes = sampleOpenableQuotes()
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

// Spec 0008: December 2026 of the design's S-1.
export function sampleCategories(): ExpenseCategory[] {
  return ['Personel', 'Kira', 'Pazarlama', 'Yazılım', 'Vergi ve SGK', 'Diğer'].map((name, i) => ({
    id: `cat-${i + 1}`,
    name,
  }))
}

export function sampleExpenses(): ExpenseDetail[] {
  const expense = (
    id: string,
    date: string,
    category: number,
    description: string | null,
    amount: string,
    monthly = false,
    lastMonth: string | null = null,
  ): ExpenseDetail => ({
    id,
    date,
    categoryId: `cat-${category}`,
    categoryName: sampleCategories()[category - 1]?.name ?? '',
    amount,
    description,
    recurrence: monthly ? 'Monthly' : 'None',
    lastMonth,
    version: 1,
  })
  return [
    expense('e-1', '2026-12-23', 5, 'Geçici vergi', '9500.00'),
    expense('e-2', '2026-12-10', 3, 'Fuar standı', '12000.00'),
    expense('e-3', '2026-01-01', 1, 'Maaşlar', '62000.00', true),
    expense('e-4', '2026-01-01', 2, 'Ofis kirası', '18000.00', true),
    expense('e-5', '2026-06-01', 4, null, '4500.50', true, '2027-06'),
  ]
}

export const emptyProjection: ProjectionSummary = {
  months: Array.from({ length: 12 }, (_, i) => ({
    period: `2027-${String(i + 1).padStart(2, '0')}`,
    income: '0.00',
    expense: '0.00',
    oneTimeExpense: '0.00',
    net: '0.00',
    cumulativeNet: '0.00',
  })),
  totalIncome: '0.00',
  totalExpense: '0.00',
  totalNet: '0.00',
  beyond: { amount: '0.00', firstMonth: null, lastMonth: null },
  overdue: '0.00',
  overdueCount: 0,
}

/** Owner and Finance only, as the API has it. */
const mayUseExpenses = () =>
  backend.signedIn?.role === 'Owner' || backend.signedIn?.role === 'Finance'

const countsIn = (e: ExpenseDetail, month: string) =>
  e.recurrence === 'Monthly'
    ? e.date.slice(0, 7) <= month && (e.lastMonth === null || month <= e.lastMonth)
    : e.date.slice(0, 7) === month

const expenseChanged = () =>
  HttpResponse.json(
    {
      status: 409,
      code: 'expense_changed',
      detail: 'Gider bu arada değişti; sayfayı yenileyip tekrar deneyin.',
      traceId: TRACE_ID,
    },
    { status: 409 },
  )

const filled = (input: ExpenseInput) => ({
  ...input,
  amount: input.amount.includes('.') ? input.amount : `${input.amount}.00`,
  categoryName: backend.categories.find((c) => c.id === input.categoryId)?.name ?? '',
})

const total = (expenses: ExpenseDetail[]) =>
  fromKurus(expenses.reduce((all, e) => all + toKurus(e.amount), 0n))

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
      tags: [],
    },
    {
      id: 'c-2',
      title: 'Doruk Gıda',
      contactName: null,
      email: null,
      phone: null,
      openQuoteCount: 1,
      tags: [],
    },
    {
      id: 'c-3',
      title: 'Atlas Tekstil',
      contactName: null,
      email: null,
      phone: null,
      openQuoteCount: 1,
      tags: [],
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

// Spec 0005: jobs and revenue plans.
const MONTH = '2026-12'

// Spec 0006: a line nothing has been collected of yet, on the server's fixed day.
export const TODAY = '2026-12-25'
const waiting = {
  status: 'Waiting' as const,
  daysOverdue: 0,
  collectedOn: null,
  collectedByName: null,
  note: null,
  isRemainder: false,
}
const daysOverdue = (period: string) => {
  const [year = 0, month = 0] = period.split('-').map(Number)
  return Math.max(0, (Date.parse(TODAY) - Date.UTC(year, month, 0)) / 86_400_000)
}

/** The plan the server would make; the default is the whole amount in the current month (R-2). */
function planLines(plan: RevenuePlanInput | undefined, amount: string): JobDetail['lines'] {
  const first = plan?.firstMonth ?? MONTH
  const months =
    plan?.kind === 'OpenEnded'
      ? periodRange(first, addMonths(MONTH, 12))
      : plan?.kind === 'Monthly'
        ? periodRange(first, plan.lastMonth ?? first)
        : periodRange(first, addMonths(first, (plan?.installments ?? 1) - 1))
  const amounts =
    plan?.kind === 'OpenEnded'
      ? months.map(() => toKurus(amount))
      : splitKurus(toKurus(amount), months.length)
  return months.map((period, i) => ({
    id: `line-${period}`,
    period,
    amount: fromKurus(amounts[i] ?? 0n),
    ...waiting,
  }))
}

const planTotal = (job: Pick<JobDetail, 'status' | 'lines'>) =>
  fromKurus(
    job.lines
      .filter((l) => job.status !== 'Cancelled' || l.status === 'Collected')
      .reduce((total, l) => total + toKurus(l.amount), 0n),
  )

function newJob(
  source: Pick<JobDetail, 'title' | 'customerId' | 'customerTitle' | 'quoteId' | 'quoteNumber'>,
  sequence: number,
  contractAmount: string,
  plan?: RevenuePlanInput,
): JobDetail {
  const lines = planLines(plan, contractAmount)
  return {
    title: source.title,
    customerId: source.customerId,
    customerTitle: source.customerTitle,
    quoteId: source.quoteId,
    quoteNumber: source.quoteNumber,
    id: `j-${sequence}`,
    number: `İŞ-${String(sequence).padStart(3, '0')}`,
    contractAmount,
    allocation: plan?.kind ?? 'OneTime',
    installmentCount: plan?.installments ?? null,
    planEdited: false,
    firstMonth: plan?.firstMonth ?? MONTH,
    plannedThrough: plan?.kind === 'OpenEnded' ? addMonths(MONTH, 12) : null,
    endMonth: null,
    status: 'Active',
    planTotal: planTotal({ status: 'Active', lines }),
    version: 1,
    today: TODAY,
    lines,
  }
}

export function sampleJobs(): JobDetail[] {
  const direct = { quoteId: null, quoteNumber: null }
  const terms = { installments: null, lastMonth: null, firstMonth: MONTH }
  const job = (title: string, customerId: string, customerTitle: string) => ({
    ...direct,
    title,
    customerId,
    customerTitle,
  })
  return [
    newJob(
      {
        ...job('Web Portalı', 'c-1', 'Vega Lojistik'),
        quoteId: 'q-33',
        quoteNumber: 'TKF-2026-033',
      },
      4,
      '100000.00',
      { ...terms, kind: 'Installments', installments: 3 },
    ),
    newJob(job('Yıllık Bakım', 'c-2', 'Doruk Gıda'), 3, '40000.00', {
      ...terms,
      kind: 'OpenEnded',
    }),
    newJob(job('Kontrol Paneli Yenileme', 'c-3', 'Atlas Tekstil'), 2, '285000.00'),
    {
      ...newJob(job('Envanter Danışmanlığı', 'c-3', 'Atlas Tekstil'), 1, '90000.00'),
      status: 'Cancelled',
      planTotal: '0.00',
    },
  ]
}

export function sampleOpenableQuotes(): OpenableQuote[] {
  return [
    {
      id: 'q-30',
      number: 'TKF-2026-030',
      title: 'Silo İzleme',
      customerTitle: 'Doruk Gıda',
      amount: '250000.00',
    },
  ]
}

function jobRowOf(job: JobDetail): JobRow {
  return {
    id: job.id,
    number: job.number,
    title: job.title,
    customerId: job.customerId,
    customerTitle: job.customerTitle,
    contractAmount: job.contractAmount,
    allocation: job.allocation,
    installmentCount: job.installmentCount,
    planEdited: job.planEdited,
    endMonth: job.endMonth,
    status: job.status,
  }
}

export interface StoredTargets {
  version: number
  months: (string | null)[]
  quarters: (string | null)[]
  history: TargetHistoryItem[]
}

/** A stored year from whole lira amounts; missing ones are "no target". */
export function storedTargets(
  months: (number | null)[],
  quarters: (number | null)[] = [],
  history: TargetHistoryItem[] = [],
): StoredTargets {
  const cells = (count: number, amounts: (number | null)[]) =>
    Array.from({ length: count }, (_, i) => {
      const amount = amounts[i]
      return amount === null || amount === undefined ? null : `${amount}.00`
    })
  return { version: 1, months: cells(12, months), quarters: cells(4, quarters), history }
}

export function targetYear(year: number): TargetYear {
  const stored = backend.targets[year]
  const { months, quarters, history } = stored ?? storedTargets([])
  const total = (amounts: (string | null)[]) => {
    const given = amounts.filter((a) => a !== null)
    return given.length === 0 ? null : sum(given)
  }
  return {
    year,
    years: [2025, 2026, 2027],
    version: stored?.version ?? null,
    months: months.map((amount, i) => ({
      period: `${year}-${String(i + 1).padStart(2, '0')}`,
      amount,
    })),
    quarters: quarters.map((manual, i) => {
      const monthsTotal = total(months.slice(i * 3, i * 3 + 3))
      const difference =
        Number.parseInt(manual ?? '0', 10) - Number.parseInt(monthsTotal ?? '0', 10)
      return {
        quarter: i + 1,
        monthsTotal,
        manual,
        difference: manual === null || difference === 0 ? null : `${difference}.00`,
      }
    }),
    total: total(months),
    history,
  }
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

const jobRefused = (code: string, detail: string) =>
  HttpResponse.json({ status: 409, code, detail, traceId: TRACE_ID }, { status: 409 })

const jobChanged = () =>
  jobRefused('job_changed', 'İş bu arada değişti; sayfayı yenileyip tekrar deneyin.')

/** One change of a job by its owner: found, not stale, applied, saved under a new version. */
async function changeJob(
  request: Request,
  id: unknown,
  name: string,
  change: (job: JobDetail, body: Record<string, unknown>) => Response | undefined,
  roles: Role[] = ['Owner'],
) {
  if (!authorized(request)) return unauthorized()
  if (!backend.signedIn || !roles.includes(backend.signedIn.role)) return forbidden()
  const body = (await request.json()) as Record<string, unknown>
  backend.calls.push(`${name} ${JSON.stringify(body)}`)
  const job = backend.jobs.find((j) => j.id === id)
  if (!job) return notFound()
  if (body.version !== job.version) return jobChanged()
  const refused = change(job, body)
  if (refused) return refused
  job.version += 1
  job.planTotal = planTotal(job)
  return HttpResponse.json(job)
}

const nextJob = () => backend.jobs.length + 1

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
  // Shaped like the server's: the client reads whose it is (sub, role), nothing else.
  const { userId: sub, role } = backend.signedIn ?? {}
  const claims = btoa(JSON.stringify({ sub, role, jti: ++tokenSeq }))
  backend.validToken = `header.${claims}.signature`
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
  quarterPercent: null,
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
  // B-45: the customer links this user made that still open an open quote.
  http.get('*/api/users/:id/approval-links', ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    if (backend.signedIn?.role !== 'Owner') return forbidden()
    const user = backend.users.find((u) => u.id === params.id)
    if (!user) return notFound()
    return HttpResponse.json(
      backend.quotes.flatMap((q) =>
        q.approvalLink?.createdByName === user.displayName &&
        (q.status === 'Sent' || q.status === 'InRevision')
          ? {
              linkId: `link-${q.id}`,
              quoteId: q.id,
              number: q.number,
              title: q.title,
              customerTitle: q.customerTitle,
              expiresAt: q.approvalLink.expiresAt,
            }
          : [],
      ),
    )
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
    if (params.action === 'cancel-invitation') {
      if (user.status !== 'Invited')
        return conflict('user_state', 'Bu işlem kullanıcının şu anki durumunda yapılamaz.')
      backend.users = backend.users.filter((u) => u !== user)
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

// Spec 0009: customer link and public approval page.
export const PUBLIC_KEY = 'k'.repeat(43)

/** A sent quote as a customer sees it; the page reads `backend.publicQuote` with `PUBLIC_KEY`. */
export const samplePublicQuote = (): PublicQuote => ({
  state: 'Open',
  organization: 'Boreas Mühendislik A.Ş.',
  number: 'TKF-2026-044',
  title: 'Paketleme Hattı Otomasyonu',
  revision: 0,
  amount: '480000.00',
  scopeNote: 'Konveyör, PLC ve devreye alma.\nEğitim dahildir.',
  validUntil: '2027-01-20',
  linkExpiresAt: '2027-01-15T13:05:00Z',
  approval: null,
})

/** The answer every public call shares: limited, unknown key, or none of the two. */
function refusedPublicCall(request: Request) {
  if (backend.publicRetryAfter !== null)
    return HttpResponse.json(
      { status: 429, code: 'rate_limited', traceId: TRACE_ID },
      { status: 429, headers: { 'Retry-After': String(backend.publicRetryAfter) } },
    )
  if (!backend.publicQuote || request.headers.get('Authorization') !== `QuoteKey ${PUBLIC_KEY}`)
    return HttpResponse.json(
      { status: 404, code: 'link_invalid', traceId: TRACE_ID },
      { status: 404 },
    )
  return undefined
}

const approvalHandlers = [
  http.post('*/api/quotes/:id/approval-link', ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    if (!canWrite()) return forbidden()
    const quote = visible().find((q) => q.id === params.id)
    if (!quote) return notFound()
    backend.calls.push(`link-create ${quote.id}`)
    const count = backend.calls.filter((c) => c.startsWith('link-create')).length
    const key = `anahtar-${count}`
    const expiresAt = '2027-01-15T13:05:00Z'
    quote.approvalLink = {
      createdByName: backend.signedIn?.displayName ?? '',
      createdAt: '2026-12-25T13:05:00Z',
      expiresAt,
    }
    return HttpResponse.json({ key, expiresAt, quote }, { status: 201 })
  }),
  http.post('*/api/quotes/:id/approval-link/revoke', ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    if (!canWrite()) return forbidden()
    const quote = visible().find((q) => q.id === params.id)
    if (!quote) return notFound()
    backend.calls.push(`link-revoke ${quote.id}`)
    quote.approvalLink = null
    return HttpResponse.json(quote)
  }),
  http.get('*/public/quote', ({ request }) => {
    backend.calls.push('public-quote')
    return refusedPublicCall(request) ?? HttpResponse.json(backend.publicQuote)
  }),
  http.post('*/public/quote/approval', async ({ request }) => {
    const body = (await request.json()) as { revision: number; name: string }
    backend.calls.push(`public-approve ${JSON.stringify(body)}`)
    const refused = refusedPublicCall(request)
    if (refused) return refused
    const quote = backend.publicQuote
    if (!quote) return notFound()
    if (quote.state !== 'Open') return jobRefused('approval_closed', 'Teklif onaya kapalı.')
    if (body.revision !== quote.revision) return changed()
    backend.publicQuote = {
      ...quote,
      state: 'Approved',
      approval: { name: body.name, approvedAt: '2026-12-25T13:05:00Z' },
    }
    return HttpResponse.json(backend.publicQuote)
  }),
]

export const handlers = [
  ...userHandlers,
  ...approvalHandlers,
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
  http.get('*/api/targets', ({ request }) => {
    if (!authorized(request)) return unauthorized()
    if (backend.signedIn?.role !== 'Owner') return forbidden()
    const year = new URL(request.url).searchParams.get('year')
    backend.calls.push(`targets ${year ?? 'current'}`)
    return HttpResponse.json(targetYear(Number(year ?? 2026)))
  }),
  http.put('*/api/targets', async ({ request }) => {
    if (!authorized(request)) return unauthorized()
    if (backend.signedIn?.role !== 'Owner') return forbidden()
    const body = (await request.json()) as TargetsInput
    backend.calls.push(`targets-save ${JSON.stringify(body)}`)
    const stored = backend.targets[body.year]
    if ((stored?.version ?? null) !== body.version)
      return HttpResponse.json(
        {
          status: 409,
          code: 'targets_changed',
          detail: 'Hedefler bu arada değişti; sayfayı yenileyip tekrar deneyin.',
          traceId: TRACE_ID,
        },
        { status: 409 },
      )
    const wire = (amount: string | null) => (amount === null ? null : `${amount}.00`)
    const months = body.months.map(wire)
    const changes = months.flatMap((after, i): TargetHistoryItem[] => {
      const before = stored?.months[i] ?? null
      if (before === after) return []
      const period = `${body.year}-${String(i + 1).padStart(2, '0')}`
      const by = backend.signedIn?.displayName ?? null
      return [{ at: '2026-12-20T09:00:00Z', by, period, quarter: null, before, after }]
    })
    backend.targets[body.year] = {
      version: (stored?.version ?? 0) + 1,
      months,
      quarters: body.quarters.map(wire),
      history: [...changes.reverse(), ...(stored?.history ?? [])],
    }
    return HttpResponse.json(targetYear(body.year))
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
      plan?: RevenuePlanInput
    }
    backend.calls.push(`close ${JSON.stringify(body)}`)
    if (body.version !== quote.version) return changed()
    quote.status = body.outcome
    quote.lossReason = body.lossReason
    quote.wonAmount = body.outcome === 'Won' ? (quote.revisions.at(-1)?.amount ?? null) : null
    quote.ageDays = null
    quote.expired = false
    quote.version += 1
    if (body.outcome === 'Won') {
      const job = newJob(
        { ...quote, quoteId: quote.id, quoteNumber: quote.number },
        nextJob(),
        quote.wonAmount ?? '0.00',
        body.plan,
      )
      backend.jobs.unshift(job)
      quote.job = { id: job.id, number: job.number }
    }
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
      tags: body.tags ?? [],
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
  // Spec 0005: jobs and revenue plans.
  http.get('*/api/jobs', ({ request }) => {
    if (!authorized(request)) return unauthorized()
    backend.calls.push(`jobs${new URL(request.url).search}`)
    const params = new URL(request.url).searchParams
    const status = params.get('status')
    const search = fold(params.get('q') ?? '')
    const items = backend.jobs
      .filter((j) => !status || j.status.toLowerCase() === status)
      .filter(
        (j) =>
          !search ||
          [j.number, j.title, j.customerTitle].some((text) => fold(text).includes(search)),
      )
      .map(jobRowOf)
    const activeCount = backend.jobs.filter((j) => j.status === 'Active').length
    return HttpResponse.json({ summary: { activeCount }, items })
  }),
  http.get('*/api/jobs/openable-quotes', ({ request }) => {
    if (!authorized(request)) return unauthorized()
    return backend.signedIn?.role === 'Owner'
      ? HttpResponse.json(backend.openableQuotes)
      : forbidden()
  }),
  http.get('*/api/jobs/:id', ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    const job = backend.jobs.find((j) => j.id === params.id)
    return job ? HttpResponse.json(job) : notFound()
  }),
  http.post('*/api/jobs', async ({ request }) => {
    if (!authorized(request)) return unauthorized()
    if (backend.signedIn?.role !== 'Owner') return forbidden()
    const body = (await request.json()) as {
      quoteId?: string
      customerId?: string
      title?: string
      amount?: string
      plan: RevenuePlanInput
    }
    backend.calls.push(`job-create ${JSON.stringify(body)}`)
    const quote = backend.openableQuotes.find((q) => q.id === body.quoteId)
    const customer = backend.customers.find((c) =>
      quote ? c.title === quote.customerTitle : c.id === body.customerId,
    )
    if (!customer) return notFound()
    const job = newJob(
      {
        title: quote?.title ?? body.title ?? '',
        customerId: customer.id,
        customerTitle: customer.title,
        quoteId: quote?.id ?? null,
        quoteNumber: quote?.number ?? null,
      },
      nextJob(),
      quote?.amount ?? body.amount ?? '0.00',
      body.plan,
    )
    backend.jobs.unshift(job)
    backend.openableQuotes = backend.openableQuotes.filter((q) => q !== quote)
    return HttpResponse.json(job, { status: 201 })
  }),
  http.put('*/api/jobs/:id/plan', ({ request, params }) =>
    changeJob(request, params.id, 'plan', (job, body) => {
      const added = (body.lines as PlanLine[]).map((line, i) => ({
        ...waiting,
        ...line,
        id: line.id ?? `line-new-${i}`,
      }))
      job.lines = [...job.lines.filter((l) => l.status === 'Collected'), ...added].sort((a, b) =>
        a.period.localeCompare(b.period),
      )
      job.planEdited = true
      return undefined
    }),
  ),
  http.post('*/api/jobs/:id/end', ({ request, params }) =>
    changeJob(request, params.id, 'end', (job, body) => {
      const lastMonth = body.lastMonth as string
      job.lines = job.lines.filter((l) => l.status === 'Collected' || l.period <= lastMonth)
      job.endMonth = lastMonth
      job.plannedThrough = lastMonth
      return undefined
    }),
  ),
  http.post('*/api/jobs/:id/complete', ({ request, params }) =>
    changeJob(request, params.id, 'complete', (job) => {
      if (job.lines.some((l) => l.status === 'Waiting'))
        return jobRefused('job_has_waiting_lines', 'Bekleyen satır varken iş tamamlanamaz.')
      job.status = 'Completed'
      return undefined
    }),
  ),
  http.post('*/api/jobs/:id/cancel', ({ request, params }) =>
    changeJob(request, params.id, 'cancel', (job) => {
      job.status = 'Cancelled'
      return undefined
    }),
  ),
  // Spec 0006: collections.
  http.get('*/api/collections', ({ request }) => {
    if (!authorized(request)) return unauthorized()
    const view = new URL(request.url).searchParams.get('view') ?? 'overdue'
    backend.calls.push(`collections ${view}`)
    const items = backend.jobs
      .flatMap((job) => job.lines.map((line) => collectionItem(job, line)))
      .filter((line) => {
        if (view === 'collected') return line.status === 'Collected'
        const job = backend.jobs.find((j) => j.id === line.jobId)
        if (line.status !== 'Waiting' || job?.status !== 'Active') return false
        if (view === 'overdue') return line.period < MONTH
        return view === 'thisMonth' ? line.period === MONTH : line.period > MONTH
      })
      .sort((a, b) => a.period.localeCompare(b.period))
    const total = fromKurus(items.reduce((sum, line) => sum + toKurus(line.amount), 0n))
    return HttpResponse.json({ today: TODAY, view, total, count: items.length, items })
  }),
  http.post('*/api/jobs/:id/lines/:lineId/collect', ({ request, params }) =>
    changeJob(
      request,
      params.id,
      'collect',
      (job, body) => {
        const line = job.lines.find((l) => l.id === params.lineId)
        if (!line) return notFound()
        const rest = toKurus(line.amount) - toKurus(body.amount as string)
        const at = job.lines.indexOf(line)
        const collected = {
          ...line,
          amount: body.amount as string,
          status: 'Collected' as const,
          daysOverdue: 0,
          collectedOn: body.collectedOn as string,
          collectedByName: backend.signedIn?.displayName ?? null,
          note: body.note as string | null,
        }
        const remainder = { ...line, id: `${line.id}-rest`, amount: fromKurus(rest) }
        job.lines = job.lines.toSpliced(
          at,
          1,
          collected,
          ...(rest > 0n ? [{ ...remainder, isRemainder: true }] : []),
        )
        return undefined
      },
      ['Owner', 'Finance'],
    ),
  ),
  http.post('*/api/jobs/:id/lines/:lineId/undo-collection', ({ request, params }) =>
    changeJob(
      request,
      params.id,
      'undo',
      (job) => {
        job.lines = job.lines.map((line) =>
          line.id === params.lineId
            ? {
                ...line,
                ...waiting,
                isRemainder: line.isRemainder,
                daysOverdue: daysOverdue(line.period),
              }
            : line,
        )
        return undefined
      },
      ['Owner', 'Finance'],
    ),
  ),
  // Spec 0008: expenses, categories and the projection.
  http.get('*/api/scorecard/projection', ({ request }) => {
    if (!authorized(request)) return unauthorized()
    return HttpResponse.json(emptyProjection)
  }),
  http.get('*/api/expense-categories', ({ request }) => {
    if (!authorized(request)) return unauthorized()
    return mayUseExpenses() ? HttpResponse.json(backend.categories) : forbidden()
  }),
  http.post('*/api/expense-categories', async ({ request }) => {
    if (!authorized(request)) return unauthorized()
    if (!mayUseExpenses()) return forbidden()
    const { name } = (await request.json()) as { name: string }
    backend.calls.push(`category ${name}`)
    const taken = backend.categories.find((c) => fold(c.name) === fold(name))
    if (taken)
      return HttpResponse.json(
        {
          status: 409,
          code: 'category_exists',
          detail: `Bu adla bir kategori zaten var: ${taken.name}.`,
          traceId: TRACE_ID,
        },
        { status: 409 },
      )
    const category = { id: `cat-${backend.categories.length + 1}`, name }
    backend.categories.push(category)
    return HttpResponse.json(category, { status: 201 })
  }),
  http.get('*/api/expenses', ({ request }) => {
    if (!authorized(request)) return unauthorized()
    if (!mayUseExpenses()) return forbidden()
    const params = new URL(request.url).searchParams
    backend.calls.push(`expenses${new URL(request.url).search}`)
    const month = params.get('month') ?? '2026-12'
    const all = backend.expenses.filter((e) => countsIn(e, month))
    const items = all.filter(
      (e) => !params.get('categoryId') || e.categoryId === params.get('categoryId'),
    )
    return HttpResponse.json({
      month,
      monthTotal: total(all),
      listTotal: total(items),
      firstMonth: backend.expenses.map((e) => e.date.slice(0, 7)).sort()[0] ?? null,
      lastMonth:
        backend.expenses
          .flatMap((e) => [e.date.slice(0, 7), e.lastMonth ?? ''])
          .sort()
          .at(-1) ?? null,
      items: items.map((e) => ({ ...e, occursOn: `${month}${e.date.slice(7)}` })),
    })
  }),
  http.post('*/api/expenses', async ({ request }) => {
    if (!authorized(request)) return unauthorized()
    if (!mayUseExpenses()) return forbidden()
    const body = (await request.json()) as ExpenseInput
    backend.calls.push(`expense-create ${JSON.stringify(body)}`)
    const expense = { ...filled(body), id: `e-${backend.expenses.length + 1}`, version: 1 }
    backend.expenses.push(expense)
    return HttpResponse.json(expense, { status: 201 })
  }),
  http.get('*/api/expenses/:id', ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    const expense = backend.expenses.find((e) => e.id === params.id)
    return expense ? HttpResponse.json(expense) : notFound()
  }),
  http.put('*/api/expenses/:id', async ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    const body = (await request.json()) as ExpenseInput & { version: number }
    backend.calls.push(`expense-edit ${JSON.stringify(body)}`)
    const expense = backend.expenses.find((e) => e.id === params.id)
    if (!expense) return notFound()
    if (body.version !== expense.version) return expenseChanged()
    Object.assign(expense, filled(body), { version: expense.version + 1 })
    return HttpResponse.json(expense)
  }),
  http.post('*/api/expenses/:id/delete', async ({ request, params }) => {
    if (!authorized(request)) return unauthorized()
    const body = (await request.json()) as { version: number }
    backend.calls.push(`expense-delete ${params.id as string} ${JSON.stringify(body)}`)
    const expense = backend.expenses.find((e) => e.id === params.id)
    if (!expense) return notFound()
    if (body.version !== expense.version) return expenseChanged()
    backend.expenses = backend.expenses.filter((e) => e !== expense)
    return HttpResponse.json({ id: expense.id })
  }),
]

function collectionItem(job: JobDetail, { id, ...line }: JobLine): CollectionItem {
  return {
    ...line,
    lineId: id,
    jobId: job.id,
    jobNumber: job.number,
    jobTitle: job.title,
    customerTitle: job.customerTitle,
    jobVersion: job.version,
  }
}

/** Spec 0006: jobs whose plans have overdue lines, as the S-1 and S-6 screens show them. */
export function overdueJobs(): JobDetail[] {
  const source = (title: string, customerTitle: string) => ({
    title,
    customerTitle,
    customerId: 'c-1',
    quoteId: null,
    quoteNumber: null,
  })
  const plan = (firstMonth: string, installments: number) => ({
    kind: 'Installments' as const,
    firstMonth,
    installments,
    lastMonth: null,
  })
  return [
    newJob(source('Barkod Entegrasyonu', 'Atlas Tekstil'), 6, '60000.00', plan('2026-10', 1)),
    newJob(source('Saha Veri Toplama', 'Meridyen Tarım'), 5, '20000.00', plan('2026-11', 2)),
  ].map((job) => ({
    ...job,
    lines: job.lines.map((line) => ({ ...line, daysOverdue: daysOverdue(line.period) })),
  }))
}

backend.reset()
