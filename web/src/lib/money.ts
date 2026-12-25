// Amounts as whole kuruş in a BigInt, only for what the screens of spec 0005 preview or compare
// before saving; the server decides. No JavaScript number ever holds money (docs/conventions.md).
import type { Money } from '../api/types'
import { formatMoney } from './format'

export type KurusCheck =
  | { ok: true; kurus: bigint; wire: Money }
  | { ok: false; reason: 'required' | 'notNumber' | 'cents' | 'notPositive' }

/** What the user typed: "33.333,33", "33333,33" or "33.333". A dot only groups thousands. */
export function parseKurus(input: string): KurusCheck {
  const text = input.replace(/\s/g, '')
  if (text === '') return { ok: false, reason: 'required' }
  const match = /^(-?)([1-9]\d{0,2}(?:\.\d{3})+|\d+)(?:,(\d*))?$/.exec(text)
  if (!match) return { ok: false, reason: 'notNumber' }
  const fraction = match[3] ?? ''
  if (fraction.length > 2) return { ok: false, reason: 'cents' }
  const kurus = BigInt((match[2] ?? '0').replace(/\./g, '') + fraction.padEnd(2, '0'))
  if (match[1] === '-' || kurus === 0n) return { ok: false, reason: 'notPositive' }
  return { ok: true, kurus, wire: fromKurus(kurus) }
}

/** "33333.33" → 3333333n. */
export function toKurus(value: Money): bigint {
  const match = /^(-?)(\d+)(?:\.(\d{1,2}))?$/.exec(value)
  if (!match) throw new Error(`not an amount: ${value}`)
  const kurus = BigInt((match[2] ?? '0') + (match[3] ?? '').padEnd(2, '0'))
  return match[1] ? -kurus : kurus
}

/** 3333333n → "33333.33". */
export function fromKurus(kurus: bigint): Money {
  const digits = (kurus < 0n ? -kurus : kurus).toString().padStart(3, '0')
  return `${kurus < 0n ? '-' : ''}${digits.slice(0, -2)}.${digits.slice(-2)}`
}

/** "100000.00" → "₺100.000,00": a plan's amounts always show their kuruş. */
export function formatExact(value: Money): string {
  const text = formatMoney(value)
  return text.includes(',') ? text : `${text},00`
}

/** "33333.33" → "33.333,33" for an input field. */
export function amountToInput(value: Money): string {
  return formatExact(value).replace('₺', '')
}

/** The server's split (BR-12): each month rounded down to the kuruş, the remainder on the last. */
export function splitKurus(total: bigint, months: number): bigint[] {
  const each = total / BigInt(months)
  return Array.from({ length: months }, (_, i) =>
    i === months - 1 ? total - each * BigInt(months - 1) : each,
  )
}
