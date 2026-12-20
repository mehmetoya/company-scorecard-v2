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
