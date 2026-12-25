// Wire types of the internal API. Money travels as a decimal string and is never parsed into a number.
export type Role = 'Owner' | 'Sales' | 'Finance' | 'Viewer'

export type Money = string

export interface Me {
  userId: string
  displayName: string
  role: Role
  organizationName: string
}

export interface MonthPoint {
  period: string
  target: Money | null
  actual: Money
}

export interface OverdueItem {
  jobTitle: string
  period: string
  amount: Money
  daysOverdue: number
}

export interface ExpenseShare {
  category: string
  amount: Money
}

export interface ScorecardSummary {
  organizationName: string
  quarterLabel: string
  month: string
  quarterTarget: Money | null
  quarterActual: Money
  openPipeline: Money
  openQuoteCount: number
  monthIncome: Money
  monthExpense: Money
  monthNet: Money
  overdue: Money
  overdueCount: number
  lastSixMonths: MonthPoint[]
  overdueItems: OverdueItem[]
  expenseBreakdown: ExpenseShare[]
}

// Spec 0003: customers and quotes.
export type QuoteStatus = 'Draft' | 'Sent' | 'InRevision' | 'Won' | 'Lost' | 'Abandoned'

export type LossReason = 'Price' | 'Competitor' | 'Timing' | 'Other'

export type QuoteOutcome = 'Won' | 'Lost' | 'Abandoned'

export type StatusFilter = 'all' | 'open' | 'closed'

export interface Customer {
  id: string
  title: string
  contactName: string | null
  email: string | null
  phone: string | null
  openQuoteCount: number
}

export interface CustomerInput {
  title: string
  contactName: string | null
  email: string | null
  phone: string | null
}

export interface QuoteRow {
  id: string
  number: string
  revision: number
  title: string
  customerId: string
  customerTitle: string
  responsibleUserId: string
  responsibleName: string
  amount: Money
  status: QuoteStatus
  lossReason: LossReason | null
  ageDays: number | null
  expired: boolean
  version: number
}

/** Spec 0004: the last 12 months; the percent is null when nothing was decided. */
export interface WinRate {
  won: number
  lost: number
  abandoned: number
  decided: number
  percent: number | null
  lossReasons: { reason: LossReason; count: number }[]
}

/** Spec 0004: someone a quote may be handed to. */
export interface Assignee {
  id: string
  name: string
  role: Role
}

export interface Pipeline {
  summary: { openCount: number; openTotal: Money }
  winRate: WinRate
  items: QuoteRow[]
  responsibles: { id: string; name: string }[]
}

export interface Revision {
  number: number
  amount: Money
  validUntil: string
  scopeNote: string | null
  createdAt: string
  sentAt: string | null
}

export interface QuoteDetail {
  id: string
  number: string
  title: string
  customerId: string
  customerTitle: string
  responsibleUserId: string
  responsibleName: string
  status: QuoteStatus
  lossReason: LossReason | null
  wonAmount: Money | null
  ageDays: number | null
  expired: boolean
  version: number
  revisions: Revision[]
}

/** What the quote form sends: the amount as whole lira digits, the date as YYYY-MM-DD. */
export interface QuoteInput {
  customerId: string
  title: string
  amount: string
  validUntil: string
  scopeNote: string | null
}

export interface RevisionInput {
  amount: string
  validUntil: string
  scopeNote: string | null
}

/** Spec 0010: a user as the Owner's list shows it. */
export type UserStatus = 'Active' | 'Invited' | 'Closed'

export interface UserAccount {
  id: string
  displayName: string
  email: string
  role: Role
  status: UserStatus
  /** Only while an invitation waits. */
  linkExpiresAt: string | null
  linkExpired: boolean
}

/** A one-time link's key: the server returns it once and keeps only its hash. */
export interface UserLink {
  user: UserAccount
  key: string
  expiresAt: string
}

export interface LinkView {
  purpose: 'Invitation' | 'PasswordReset'
  email: string
  organizationName: string
  invitedBy: string
  role: Role
}
