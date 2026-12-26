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
  /** Whole percent of the target; null when there is no target or it is zero (spec 0007). */
  quarterPercent: number | null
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
  /** Spec 0012, R-10: in the order they were given. */
  tags: string[]
}

export interface CustomerInput {
  title: string
  contactName: string | null
  email: string | null
  phone: string | null
  /** Left out: the tags stay as they are. */
  tags?: string[]
}

/** Spec 0012: one problem in an imported file, placed as Excel names it. */
export interface ImportError {
  row: number
  column: string
  header: string
  value: string
  message: string
}

/** A row of the preview, its cells in the template's column order; dates and amounts in the API's form. */
export interface ImportRow {
  row: number
  cells: (string | null)[]
  skipped: boolean
}

export interface ImportReport {
  saved: boolean
  rowCount: number
  newCount: number
  skippedCount: number
  skippedRows: number[]
  newTotal: Money | null
  ignoredColumns: string[]
  errorCount: number
  /** The first of them; `errorCount` counts them all. */
  errors: ImportError[]
  rows: ImportRow[]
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
  /** The job a won quote opened (spec 0005). */
  job?: { id: string; number: string } | null
  /** The customer link in force, never its key (spec 0009). */
  approvalLink?: { createdByName: string; createdAt: string; expiresAt: string } | null
}

/** The only answer that carries a customer link's key (spec 0009, S-1). */
export interface CreatedApprovalLink {
  key: string
  expiresAt: string
  quote: QuoteDetail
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

// Spec 0005: jobs and revenue plans. Months travel as "YYYY-MM".
export type AllocationKind = 'OneTime' | 'Installments' | 'Monthly' | 'OpenEnded'

export type JobStatus = 'Active' | 'Completed' | 'Cancelled'

export type JobStatusFilter = 'all' | 'active' | 'completed' | 'cancelled'

export type RevenueLineStatus = 'Waiting' | 'Collected'

export interface RevenuePlanInput {
  kind: AllocationKind
  firstMonth: string
  installments: number | null
  lastMonth: string | null
}

export interface JobRow {
  id: string
  number: string
  title: string
  customerId: string
  customerTitle: string
  /** An open-ended job's amount is each month's amount. */
  contractAmount: Money
  allocation: AllocationKind
  installmentCount: number | null
  planEdited: boolean
  endMonth: string | null
  status: JobStatus
}

export interface JobList {
  summary: { activeCount: number }
  items: JobRow[]
}

export interface JobLine {
  id: string
  period: string
  amount: Money
  status: RevenueLineStatus
  /** Spec 0006: 0 unless the line waits in an active job and its month has passed (BR-5). */
  daysOverdue: number
  collectedOn: string | null
  collectedByName: string | null
  note: string | null
  /** What was left over when its line was partly collected (BR-13). */
  isRemainder: boolean
}

export interface JobDetail extends JobRow {
  quoteId: string | null
  quoteNumber: string | null
  firstMonth: string
  /** Open-ended jobs: the last month planned so far. */
  plannedThrough: string | null
  /** A cancelled job's waiting lines are not in it. */
  planTotal: Money
  version: number
  /** The organization's day, YYYY-MM-DD. */
  today: string
  lines: JobLine[]
}

export interface OpenableQuote {
  id: string
  number: string
  title: string
  customerTitle: string
  amount: Money
}

/** From a won quote, or directly from a customer, a title and an amount. */
export type JobInput = { plan: RevenuePlanInput } & (
  { quoteId: string } | { customerId: string; title: string; amount: string }
)

/** A waiting line to keep (with its id) or to add (without one). */
export interface PlanLine {
  id: string | null
  period: string
  amount: string
}

// Spec 0006: collections.
export type CollectionView = 'overdue' | 'thisMonth' | 'upcoming' | 'collected'

/** A revenue line with its job; `jobVersion` is what a change of it sends back. */
export interface CollectionItem extends Omit<JobLine, 'id'> {
  jobId: string
  jobNumber: string
  jobTitle: string
  customerTitle: string
  jobVersion: number
  lineId: string
}

export interface CollectionList {
  /** The organization's day, YYYY-MM-DD. */
  today: string
  total: Money
  count: number
  items: CollectionItem[]
}

export interface CollectionInput {
  version: number
  collectedOn: string
  amount: Money
  note: string | null
}

// Spec 0007: targets of one fiscal year, amounts in fiscal order; null means "no target".
export interface QuarterTarget {
  quarter: number
  monthsTotal: Money | null
  manual: Money | null
  /** Manual minus the sum of the months; null when equal or not typed. */
  difference: Money | null
}

export interface TargetHistoryItem {
  at: string
  by: string | null
  period: string | null
  quarter: number | null
  before: Money | null
  after: Money | null
}

export interface TargetYear {
  year: number
  years: number[]
  /** Null while the year has no record. */
  version: number | null
  months: { period: string; amount: Money | null }[]
  quarters: QuarterTarget[]
  total: Money | null
  history: TargetHistoryItem[]
}

/** What the targets page sends: whole lira digits, null for an empty field. */
export interface TargetsInput {
  year: number
  version: number | null
  months: (string | null)[]
  quarters: (string | null)[]
}

// Spec 0008: expenses and the projection. Months are "YYYY-MM", days "YYYY-MM-DD".
export type ExpenseRecurrence = 'None' | 'Monthly'

export interface ExpenseCategory {
  id: string
  name: string
}

export interface ExpenseDetail {
  id: string
  /** The day of a one-time expense; the first day of a monthly one. */
  date: string
  categoryId: string
  categoryName: string
  amount: Money
  description: string | null
  recurrence: ExpenseRecurrence
  /** The last month a monthly expense counts in; null while it runs on. */
  lastMonth: string | null
  version: number
}

export interface ExpenseRow extends ExpenseDetail {
  /** The day it counts on in the listed month. */
  occursOn: string
}

export interface ExpenseList {
  month: string
  /** The whole month, whatever the filter shows. */
  monthTotal: Money
  listTotal: Money
  /** The months of the organization's first and last expense, whatever the filter shows (B-29). */
  firstMonth: string | null
  lastMonth: string | null
  items: ExpenseRow[]
}

export interface ExpenseInput {
  date: string
  categoryId: string
  amount: string
  description: string | null
  recurrence: ExpenseRecurrence
  lastMonth: string | null
}

export interface ProjectionMonth {
  period: string
  income: Money
  expense: Money
  /** The part of `expense` that does not repeat. */
  oneTimeExpense: Money
  net: Money
  cumulativeNet: Money
}

export interface ProjectionBeyond {
  amount: Money
  firstMonth: string | null
  lastMonth: string | null
}

export interface ProjectionSummary {
  months: ProjectionMonth[]
  totalIncome: Money
  totalExpense: Money
  totalNet: Money
  beyond: ProjectionBeyond
  overdue: Money
  overdueCount: number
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

/** B-45: a customer link in force that this user made, and the open quote it opens. */
export interface UserApprovalLink {
  linkId: string
  quoteId: string
  number: string
  title: string
  customerTitle: string
  expiresAt: string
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
