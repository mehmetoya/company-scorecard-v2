import type { JobLine } from '../api/types'
import { formatDate } from '../lib/format'
import { strings } from '../strings.tr'

const t = strings.collections

/**
 * A line's status in words, never by colour alone: waiting, overdue with its days (BR-5), or
 * collected with the day, the person and the note.
 */
export function LineStatus({
  line,
}: {
  line: Pick<JobLine, 'status' | 'daysOverdue' | 'collectedOn' | 'collectedByName' | 'note'>
}) {
  if (line.status === 'Collected')
    return (
      <>
        <span className="status status-collected">{strings.jobs.lineStatuses.Collected}</span>
        {line.collectedOn && (
          <div className="row-sub">
            {t.collectedBy(formatDate(line.collectedOn), line.collectedByName ?? '—')}
          </div>
        )}
        {line.note && <div className="row-sub line-note">{line.note}</div>}
      </>
    )
  if (line.daysOverdue > 0)
    return (
      <>
        <span className="status status-overdue">{t.overdue}</span>
        <div className="row-flag">{t.daysOverdue(line.daysOverdue)}</div>
      </>
    )
  return <span className="status status-waiting">{strings.jobs.lineStatuses.Waiting}</span>
}
