// The allocation a user chooses when a job is opened (spec 0005, R-4): its form values, their
// checks, the plan they give, and how an allocation reads on screen.
import type { AllocationKind, JobRow, RevenuePlanInput } from '../api/types'
import { strings } from '../strings.tr'
import { formatMoney } from './format'
import { splitKurus } from './money'
import { addMonths, currentPeriod, formatPeriod, monthsBetween } from './period'

const t = strings.allocation

export const allocationKinds: AllocationKind[] = ['OneTime', 'Installments', 'Monthly', 'OpenEnded']
export const MAX_MONTHS = 60
export const HORIZON_MONTHS = 12

export interface AllocationValues {
  kind: AllocationKind
  installments: string
  firstMonth: string
  lastMonth: string
}

const errorFields = ['kind', 'installments', 'firstMonth', 'lastMonth'] as const
export type AllocationErrors = Partial<Record<(typeof errorFields)[number], string>>

/** The default (R-2): one time, in the current month. */
export function defaultAllocation(): AllocationValues {
  const month = currentPeriod()
  return { kind: 'OneTime', installments: '', firstMonth: month, lastMonth: addMonths(month, 11) }
}

export function checkAllocation(values: AllocationValues): AllocationErrors {
  const errors: AllocationErrors = {}
  if (values.kind === 'Installments') {
    const count = Number(values.installments)
    if (!/^\d{1,3}$/.test(values.installments.trim()) || count < 2 || count > MAX_MONTHS)
      errors.installments = t.installmentsRange
  }
  if (values.kind === 'Monthly') {
    const months = monthsBetween(values.firstMonth, values.lastMonth) + 1
    if (months < 1) errors.lastMonth = t.lastBeforeFirst
    else if (months > MAX_MONTHS) errors.lastMonth = t.tooManyMonths
  }
  return errors
}

/** The allocation's own errors in the server's 400. */
export function allocationErrors(fields: Record<string, string[]>): AllocationErrors {
  const errors: AllocationErrors = {}
  for (const field of errorFields) {
    const message = fields[field]?.[0]
    if (message) errors[field] = message
  }
  return errors
}

/** What the API takes; only the chosen template's own fields. */
export function toPlanInput(values: AllocationValues): RevenuePlanInput {
  return {
    kind: values.kind,
    firstMonth: values.firstMonth,
    installments: values.kind === 'Installments' ? Number(values.installments) : null,
    lastMonth: values.kind === 'Monthly' ? values.lastMonth : null,
  }
}

/** The months and amounts the server will plan; null for an open-ended or not yet valid choice. */
export function previewPlan(
  values: AllocationValues,
  total: bigint,
): { period: string; kurus: bigint }[] | null {
  if (values.kind === 'OpenEnded' || Object.keys(checkAllocation(values)).length > 0) return null
  const months =
    values.kind === 'OneTime'
      ? 1
      : values.kind === 'Installments'
        ? Number(values.installments)
        : monthsBetween(values.firstMonth, values.lastMonth) + 1
  return splitKurus(total, months).map((kurus, i) => ({
    period: addMonths(values.firstMonth, i),
    kurus,
  }))
}

type Terms = Pick<
  JobRow,
  'allocation' | 'installmentCount' | 'planEdited' | 'endMonth' | 'contractAmount'
>

/** "Eşit taksit (3)", "Aylık süresiz", or "Elle düzenlendi" once the owner rewrote the lines. */
export function allocationLabel(job: Terms): string {
  if (job.allocation === 'OpenEnded')
    return job.endMonth ? t.endedAt(formatPeriod(job.endMonth)) : t.names.OpenEnded
  if (job.planEdited) return t.edited
  return job.allocation === 'Installments' && job.installmentCount
    ? t.withCount(job.installmentCount)
    : t.names[job.allocation]
}

/** An open-ended job's contract amount is each month's amount (R-4). */
export function contractLabel(job: Terms): string {
  const amount = formatMoney(job.contractAmount)
  return job.allocation === 'OpenEnded' ? t.perMonth(amount) : amount
}
