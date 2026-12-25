import { strings } from '../strings.tr'
import type { Money } from '../api/types'

/** "12500.50" → "₺12.500,50"; string arithmetic only, no JavaScript number ever holds money. */
export function formatMoney(value: Money): string {
  const match = /^(-?)(\d+)(?:\.(\d+))?$/.exec(value)
  if (!match) return value
  const sign = match[1] ? '−' : ''
  const whole = (match[2] ?? '0').replace(/^0+(?=\d)/, '').replace(/\B(?=(\d{3})+(?!\d))/g, '.')
  const fraction = (match[3] ?? '').padEnd(2, '0').slice(0, 2)
  return `${sign}₺${whole}${fraction === '00' ? '' : `,${fraction}`}`
}

export function isZero(value: Money): boolean {
  return /^-?0+(\.0+)?$/.test(value)
}

/** "2026-12" → "ARALIK". */
export function monthName(period: string): string {
  const month = Number(period.slice(5, 7))
  return strings.months[month - 1] ?? period
}

/** "2026 Q4" → "Q4". */
export function quarterShort(label: string): string {
  return label.split(' ').at(-1) ?? label
}

export function initials(name: string): string {
  return name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((part) => part.charAt(0).toLocaleUpperCase('tr-TR'))
    .join('')
}

/** "2026-11-12" → "12.11.2026" (a calendar date: no time zone involved). */
export function formatDate(isoDate: string): string {
  const [year, month, day] = isoDate.slice(0, 10).split('-')
  return `${day}.${month}.${year}`
}

/** An instant as the organization's calendar day (v1 organizations are in Europe/Istanbul). */
export function formatInstantDate(isoInstant: string): string {
  return new Date(isoInstant).toLocaleDateString('tr-TR', {
    timeZone: 'Europe/Istanbul',
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
  })
}

/** An instant as the organization's day and time: "26.12.2026 14:30". */
export function formatInstantDateTime(isoInstant: string): string {
  const time = new Date(isoInstant).toLocaleTimeString('tr-TR', {
    timeZone: 'Europe/Istanbul',
    hour: '2-digit',
    minute: '2-digit',
  })
  return `${formatInstantDate(isoInstant)} ${time}`
}

/**
 * What the user typed as a whole-lira amount: "450.000" or "450 000" → "450000".
 * A comma means kuruş, which quotes do not take (spec 0003, R-2).
 */
export type AmountCheck =
  | { ok: true; digits: string }
  | { ok: false; reason: 'required' | 'notNumber' | 'cents' | 'notPositive' }

export function parseWholeLira(input: string): AmountCheck {
  const text = input.replace(/\s/g, '')
  if (text === '') return { ok: false, reason: 'required' }
  // "1.500,50", and "1.5" or "120000.50" typed with a decimal point: kuruş either way.
  if (/^-?[\d.]*\d,\d*$/.test(text) || /^-?[\d.]*\d\.\d{1,2}$/.test(text))
    return { ok: false, reason: 'cents' }
  // A dot separates thousands only in its place; dropping any other dot would change the amount (B-23).
  if (!/^-?(\d+|[1-9]\d{0,2}(\.\d{3})+)$/.test(text)) return { ok: false, reason: 'notNumber' }
  if (text.startsWith('-')) return { ok: false, reason: 'notPositive' }
  const digits = text.replace(/\./g, '').replace(/^0+(?=\d)/, '')
  if (/^0+$/.test(digits)) return { ok: false, reason: 'notPositive' }
  return { ok: true, digits }
}

/** "450000.00" → "450.000" for an input field (whole lira, thousands grouped). */
export function moneyToInput(value: string): string {
  const whole = value.split('.')[0] ?? value
  return whole.replace(/\B(?=(\d{3})+(?!\d))/g, '.')
}

/** An instant with its time of day: "25.12.2026 14:32". */
export function formatInstant(isoInstant: string): string {
  const time = new Date(isoInstant).toLocaleTimeString('tr-TR', {
    timeZone: 'Europe/Istanbul',
    hour: '2-digit',
    minute: '2-digit',
  })
  return `${formatInstantDate(isoInstant)} ${time}`
}
