import type { Ref } from 'react'
import { formatPeriod, periodRange } from '../lib/period'

/**
 * A month as a list ("Aralık 2026"): the native month input has no Turkish names in every browser.
 * The list always holds the chosen month, even one outside `from`…`to`.
 */
export function MonthSelect({
  id,
  label,
  value,
  from,
  to,
  emptyLabel,
  error,
  selectRef,
  onChange,
}: {
  id: string
  label: string
  value: string
  from: string
  to: string
  /** Offers "no month" (an empty value) under this name. */
  emptyLabel?: string
  error?: string | undefined
  selectRef?: Ref<HTMLSelectElement>
  onChange: (period: string) => void
}) {
  const months = periodRange(value && value < from ? value : from, value > to ? value : to)
  return (
    <div className="field grow">
      <label htmlFor={id}>{label}</label>
      <select
        ref={selectRef}
        id={id}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        aria-invalid={error ? true : undefined}
        aria-describedby={error ? `${id}-error` : undefined}
      >
        {emptyLabel !== undefined && <option value="">{emptyLabel}</option>}
        {months.map((month) => (
          <option key={month} value={month}>
            {formatPeriod(month)}
          </option>
        ))}
      </select>
      {error && (
        <span id={`${id}-error`} className="field-error">
          {error}
        </span>
      )}
    </div>
  )
}
