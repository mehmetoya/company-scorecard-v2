// Months travel as "YYYY-MM"; plain strings compare in calendar order.
import { strings } from '../strings.tr'

/** The current month of the organization (v1 organizations are in Europe/Istanbul). */
export function currentPeriod(now: Date = new Date()): string {
  const parts = new Intl.DateTimeFormat('en-US', {
    timeZone: 'Europe/Istanbul',
    year: 'numeric',
    month: '2-digit',
  }).formatToParts(now)
  const part = (type: string) => parts.find((p) => p.type === type)?.value ?? ''
  return `${part('year')}-${part('month')}`
}

const indexOf = (period: string) => Number(period.slice(0, 4)) * 12 + Number(period.slice(5, 7)) - 1

export function addMonths(period: string, months: number): string {
  const index = indexOf(period) + months
  const month = String((index % 12) + 1).padStart(2, '0')
  return `${Math.floor(index / 12)}-${month}`
}

/** 0 for the same month, negative when `to` is earlier. */
export function monthsBetween(from: string, to: string): number {
  return indexOf(to) - indexOf(from)
}

/** Every month from the first to the last, both included; empty when the last is earlier. */
export function periodRange(from: string, to: string): string[] {
  return Array.from({ length: Math.max(0, monthsBetween(from, to) + 1) }, (_, i) =>
    addMonths(from, i),
  )
}

/** "2026-12" → "Aralık 2026". */
export function formatPeriod(period: string): string {
  const name = strings.monthNames[Number(period.slice(5, 7)) - 1]
  return name ? `${name} ${period.slice(0, 4)}` : period
}
