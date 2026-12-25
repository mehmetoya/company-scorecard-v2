import type { QuoteStatus } from '../api/types'
import { strings } from '../strings.tr'

/** The status is read as text, never by colour alone (spec 0003, Accessibility). */
export function StatusBadge({ status }: { status: QuoteStatus }) {
  return (
    <span className={`status status-${status.toLowerCase()}`}>
      {strings.quotes.statuses[status]}
    </span>
  )
}
