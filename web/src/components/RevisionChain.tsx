import type { QuoteDetail } from '../api/types'
import { formatInstantDate, formatMoney } from '../lib/format'
import { strings } from '../strings.tr'

const t = strings.quotes

/** BR-1: every version stays visible as it was; the last one is the current one (R-5, S-1/S-4). */
export function RevisionChain({ quote, upTo }: { quote: QuoteDetail; upTo?: number }) {
  const revisions = quote.revisions.filter((r) => upTo === undefined || r.number <= upTo)
  const last = quote.revisions.at(-1)?.number
  return (
    <ol className="chain">
      {revisions.map((r) => (
        <li key={r.number} className="chain-item">
          <span className="chain-number">R{r.number}</span>
          <div className="chain-body">
            <span className="chain-amount">
              {formatMoney(r.amount)}
              {r.number === last && upTo === undefined && (
                <span className="chain-current"> {t.current}</span>
              )}
            </span>
            {r.scopeNote && <span className="chain-note">{r.scopeNote}</span>}
            <span className="chain-meta">
              {formatInstantDate(r.sentAt ?? r.createdAt)} · {r.sentAt ? t.sent : t.notSent}
            </span>
          </div>
        </li>
      ))}
    </ol>
  )
}
