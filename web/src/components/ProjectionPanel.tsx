import { useQuery } from '@tanstack/react-query'
import { SessionExpiredError } from '../api/client'
import { getProjection, projectionKey } from '../api/expenses'
import type { ProjectionBeyond, ProjectionSummary } from '../api/types'
import { formatMoney, isZero, monthName } from '../lib/format'
import { formatExact } from '../lib/money'
import { formatPeriod } from '../lib/period'
import { strings } from '../strings.tr'
import { HeroCard } from './HeroCard'

const t = strings.projection

/** "Ocak – Mayıs 2028", or "Kasım 2028 – Ocak 2029" over a year's end. */
function span({ firstMonth, lastMonth }: ProjectionBeyond): string {
  if (firstMonth === null || lastMonth === null) return ''
  const last = formatPeriod(lastMonth)
  if (firstMonth === lastMonth) return last
  const first = formatPeriod(firstMonth)
  const sameYear = firstMonth.slice(0, 4) === lastMonth.slice(0, 4)
  return `${sameYear ? first.replace(/ \d{4}$/, '') : first} – ${last}`
}

function ProjectionTable({ data }: { data: ProjectionSummary }) {
  const upper = (period: string) => `${monthName(period)} ${period.slice(0, 4)}`
  const [first, last] = [data.months[0]?.period ?? '', data.months.at(-1)?.period ?? '']
  return (
    <div className="table-box" role="region" aria-labelledby="projection-title" tabIndex={0}>
      <table className="quote-table projection-table">
        <caption id="projection-title">{t.title(upper(first), upper(last))}</caption>
        <thead>
          <tr>
            <th scope="col">{t.month}</th>
            <th scope="col" className="num">
              {t.income}
            </th>
            <th scope="col" className="num">
              {t.expense}
            </th>
            <th scope="col" className="num">
              {t.net}
            </th>
            <th scope="col" className="num">
              {t.cumulative}
            </th>
          </tr>
        </thead>
        <tbody>
          {data.months.map((m) => (
            <tr key={m.period}>
              <th scope="row">{formatPeriod(m.period)}</th>
              <td className="num">{formatExact(m.income)}</td>
              <td className="num">
                {formatExact(m.expense)}
                {!isZero(m.oneTimeExpense) && (
                  <div className="row-sub">{t.oneTime(formatMoney(m.oneTimeExpense))}</div>
                )}
              </td>
              <td className="num strong">{formatExact(m.net)}</td>
              <td className="num">{formatExact(m.cumulativeNet)}</td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <th scope="row">{t.total}</th>
            <td className="num">{formatExact(data.totalIncome)}</td>
            <td className="num">{formatExact(data.totalExpense)}</td>
            <td className="num">{formatExact(data.totalNet)}</td>
            <td />
          </tr>
        </tfoot>
      </table>
    </div>
  )
}

/** S-8 (spec 0008, R-5): the 12 months ahead. Its own query: a failure here leaves the scorecard readable. */
export function ProjectionPanel() {
  const query = useQuery({
    queryKey: projectionKey,
    queryFn: getProjection,
    // Jobs and expenses change it: like the scorecard's own figures, every visit reads it again.
    staleTime: 0,
    gcTime: 0,
  })
  if (query.isPending)
    return (
      <p role="status" className="small muted">
        {t.loading}
      </p>
    )
  if (query.isError) {
    if (query.error instanceof SessionExpiredError) return null
    return (
      <div role="alert" className="panel panel-center panel-error">
        <h2 className="panel-title-sm">{t.errorTitle}</h2>
        <button type="button" className="button-primary" onClick={() => void query.refetch()}>
          {t.retry}
        </button>
      </div>
    )
  }
  const data = query.data
  return (
    <>
      <ProjectionTable data={data} />
      <div className="hero-grid">
        <HeroCard
          label={t.beyondLabel}
          value={formatExact(data.beyond.amount)}
          detail={data.beyond.firstMonth === null ? t.noBeyond : t.beyondDetail(span(data.beyond))}
        />
        <HeroCard
          label={t.overdueLabel}
          value={formatExact(data.overdue)}
          detail={data.overdueCount === 0 ? t.noOverdue : t.overdueDetail(data.overdueCount)}
        />
      </div>
    </>
  )
}
