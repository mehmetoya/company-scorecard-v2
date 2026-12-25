// Spec 0007: reading what the user typed, and the live preview of the totals. The saved totals come
// from the API; this preview works in whole kuruş (BigInt), so no JavaScript number holds money.
import type { Money, TargetYear } from '../api/types'
import { monthName } from './format'

export type TargetProblem = 'notNumber' | 'negative' | 'cents' | 'tooLarge'

export type TargetCheck = { ok: true; digits: string | null } | { ok: false; reason: TargetProblem }

/** "120.000" → "120000", blank → null ("no target"), "0" stays "0". Dots count only as thousands. */
export function parseTarget(input: string): TargetCheck {
  const text = input.replace(/\s/g, '')
  if (text === '') return { ok: true, digits: null }
  if (/^-\d[\d.,]*$/.test(text)) return { ok: false, reason: 'negative' }
  if (/^(\d+|\d{1,3}(\.\d{3})+)$/.test(text)) {
    const digits = text.replace(/\./g, '').replace(/^0+(?=\d)/, '')
    return digits.length > 12 ? { ok: false, reason: 'tooLarge' } : { ok: true, digits }
  }
  if (/^\d[\d.]*[.,]\d*$/.test(text)) return { ok: false, reason: 'cents' }
  return { ok: false, reason: 'notNumber' }
}

export interface QuarterFigures {
  total: Money | null
  difference: Money | null
}

export interface YearFigures {
  quarters: QuarterFigures[]
  total: Money | null
}

export function savedFigures(data: TargetYear): YearFigures {
  return {
    quarters: data.quarters.map((q) => ({ total: q.monthsTotal, difference: q.difference })),
    total: data.total,
  }
}

const toMoney = (kurus: bigint): Money => {
  const abs = kurus < 0n ? -kurus : kurus
  return `${kurus < 0n ? '-' : ''}${abs / 100n}.${String(abs % 100n).padStart(2, '0')}`
}

/** The sum of the filled fields; null when none is filled, "invalid" when one cannot be read. */
function sum(inputs: string[]): bigint | null | 'invalid' {
  let total: bigint | null = null
  for (const input of inputs) {
    const check = parseTarget(input)
    if (!check.ok) return 'invalid'
    if (check.digits !== null) total = (total ?? 0n) + BigInt(check.digits) * 100n
  }
  return total
}

/** The same rules as the API (R-2, R-3) over unsaved input; an unreadable field blanks its totals (S-4). */
export function previewFigures(months: string[], quarters: string[]): YearFigures {
  const total = sum(months)
  return {
    quarters: quarters.map((typed, i) => {
      const ofMonths = sum(months.slice(i * 3, i * 3 + 3))
      if (ofMonths === 'invalid') return { total: null, difference: null }
      const manual = sum([typed])
      const difference = manual === null || manual === 'invalid' ? 0n : manual - (ofMonths ?? 0n)
      return {
        total: ofMonths === null ? null : toMoney(ofMonths),
        difference: difference === 0n ? null : toMoney(difference),
      }
    }),
    total: total === null || total === 'invalid' ? null : toMoney(total),
  }
}

/** "2026-12" → "Aralık". */
export function monthTitle(period: string): string {
  const name = monthName(period)
  return name.charAt(0) + name.slice(1).toLocaleLowerCase('tr-TR')
}
