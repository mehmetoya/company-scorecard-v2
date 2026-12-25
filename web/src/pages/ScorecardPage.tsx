import { useQuery } from '@tanstack/react-query'
import { ApiError, SessionExpiredError, apiGet } from '../api/client'
import type { ScorecardSummary } from '../api/types'
import { AppShell } from '../components/AppShell'
import { HeroCard } from '../components/HeroCard'
import { ProjectionPanel } from '../components/ProjectionPanel'
import { formatMoney, isZero, monthName, quarterShort } from '../lib/format'
import { monthTitle } from '../lib/targets'
import { formatPeriod } from '../lib/period'
import { strings } from '../strings.tr'

const t = strings.scorecard

function Loading() {
  return (
    <>
      <p role="status" className="small muted">
        {t.loading}
      </p>
      <div className="hero-grid" aria-hidden="true">
        {[0, 1, 2, 3].map((i) => (
          <div key={i} className="hero-card">
            <div className="skeleton" style={{ width: '50%', height: 10 }} />
            <div className="skeleton" style={{ width: '70%', height: 24 }} />
            <div className="skeleton" style={{ width: '40%', height: 10 }} />
          </div>
        ))}
      </div>
    </>
  )
}

// Every error the API writes carries a traceId; without one the server was not reached (spec 0011, S-1).
function Failed({ traceId, onRetry }: { traceId: string | undefined; onRetry: () => void }) {
  return (
    <div role="alert" className="panel panel-center panel-error">
      <svg
        aria-hidden="true"
        width="40"
        height="40"
        viewBox="0 0 40 40"
        fill="none"
        stroke="#dc2626"
        strokeWidth="2"
      >
        <circle cx="20" cy="20" r="15" />
        <path d="M20 12v10" />
        <path d="M20 27v1" />
      </svg>
      <div className="panel-title-sm">{traceId ? t.errorTitle : strings.unreachable.title}</div>
      <p className="panel-body">
        {traceId ? (
          <>
            {t.errorBody} <code className="trace-id">{traceId}</code>
          </>
        ) : (
          strings.unreachable.body
        )}
      </p>
      <button type="button" className="button-primary" onClick={onRetry}>
        {t.retry}
      </button>
    </div>
  )
}

function Summary({ data }: { data: ScorecardSummary }) {
  const q = quarterShort(data.quarterLabel)
  const hasSeries = data.lastSixMonths.some((m) => m.target !== null || !isZero(m.actual))
  return (
    <>
      <div className="hero-grid">
        <HeroCard
          emphasis
          label={t.targetLabel(q)}
          value={`${data.quarterTarget === null ? '—' : formatMoney(data.quarterTarget)} → ${formatMoney(data.quarterActual)}`}
          detail={
            data.quarterTarget === null
              ? t.noTarget
              : data.quarterPercent === null
                ? t.noPercent
                : t.percent(data.quarterPercent)
          }
        >
          {data.quarterTarget === null && <div className="hero-detail">{t.noPercent}</div>}
          <div className="progress-track" aria-hidden="true">
            <div
              className="progress-fill"
              style={{ width: `${Math.min(data.quarterPercent ?? 0, 100)}%` }}
            />
          </div>
        </HeroCard>
        <HeroCard
          label={t.pipelineLabel}
          value={formatMoney(data.openPipeline)}
          detail={data.openQuoteCount === 0 ? t.noOpenQuotes : t.openQuotes(data.openQuoteCount)}
        />
        <HeroCard
          label={t.netLabel}
          value={formatMoney(data.monthNet)}
          detail={t.netDetail(formatMoney(data.monthIncome), formatMoney(data.monthExpense))}
        />
        <HeroCard
          label={t.overdueLabel}
          value={formatMoney(data.overdue)}
          detail={data.overdueCount === 0 ? t.noOverdue : t.overdueCount(data.overdueCount)}
        />
      </div>
      <div className="split">
        <section className="panel panel-wide" aria-labelledby="chart-title">
          <h2 id="chart-title" className="panel-heading">
            {t.chartTitle}
          </h2>
          {hasSeries ? (
            <table className="data-table">
              <thead>
                <tr>
                  <th scope="col">{t.month}</th>
                  <th scope="col">{t.target}</th>
                  <th scope="col">{t.actual}</th>
                </tr>
              </thead>
              <tbody>
                {data.lastSixMonths.map((m) => (
                  <tr key={m.period}>
                    <th scope="row">{monthTitle(m.period)}</th>
                    <td>{m.target === null ? '—' : formatMoney(m.target)}</td>
                    <td>{formatMoney(m.actual)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          ) : (
            <div className="empty">
              <svg
                aria-hidden="true"
                width="40"
                height="40"
                viewBox="0 0 40 40"
                fill="none"
                stroke="#94a3b8"
                strokeWidth="2"
              >
                <path d="M6 34h28" />
                <path d="M11 28v-8" />
                <path d="M19 28v-14" />
                <path d="M27 28v-5" />
              </svg>
              <div className="empty-title">{t.chartEmptyTitle}</div>
              <p className="panel-body">{t.chartEmptyBody}</p>
            </div>
          )}
        </section>
        <div className="split-side">
          <section className="panel" aria-labelledby="overdue-title">
            <h2 id="overdue-title" className="panel-heading">
              {t.overdueTitle}
            </h2>
            {data.overdueItems.length === 0 ? (
              <p className="panel-text">{t.overdueEmpty}</p>
            ) : (
              <ul className="plain-list">
                {data.overdueItems.map((item, index) => (
                  // A split line can leave two equal rows (spec 0006), so the place is part of the key.
                  <li key={`${item.jobTitle}-${item.period}-${index}`}>
                    <span>
                      <span className="strong">{item.jobTitle}</span>
                      <span className="row-sub block">
                        {strings.collections.overdueItem(
                          formatPeriod(item.period),
                          item.daysOverdue,
                        )}
                      </span>
                    </span>
                    <span>{formatMoney(item.amount)}</span>
                  </li>
                ))}
              </ul>
            )}
          </section>
          <section className="panel" aria-labelledby="expense-title">
            <h2 id="expense-title" className="panel-heading">
              {t.expenseTitle(monthName(data.month))}
            </h2>
            {data.expenseBreakdown.length === 0 ? (
              <p className="panel-text">{t.expenseEmpty}</p>
            ) : (
              <ul className="plain-list">
                {data.expenseBreakdown.map((share) => (
                  <li key={share.category}>
                    <span>{share.category}</span>
                    <span>{formatMoney(share.amount)}</span>
                  </li>
                ))}
                <li className="list-total">
                  <span>{t.expenseTotal}</span>
                  <span>{formatMoney(data.monthExpense)}</span>
                </li>
              </ul>
            )}
          </section>
        </div>
      </div>
      <ProjectionPanel />
    </>
  )
}

export function ScorecardPage() {
  const query = useQuery({
    queryKey: ['scorecard'],
    queryFn: () => apiGet<ScorecardSummary>('/api/scorecard'),
    // The open pipeline is never cached (docs/architecture.md): every visit reads it again.
    staleTime: 0,
    gcTime: 0,
  })
  const data = query.data

  let body
  if (query.isPending || (query.isError && query.isFetching)) {
    body = <Loading />
  } else if (query.isError) {
    // A lost session is handled by the auth provider (S-3); anything else is S-6.
    body =
      query.error instanceof SessionExpiredError ? null : (
        <Failed
          traceId={query.error instanceof ApiError ? query.error.traceId : undefined}
          onRetry={() => void query.refetch()}
        />
      )
  } else {
    body = <Summary data={query.data} />
  }

  return (
    <AppShell title={data ? t.headerTitle(data.quarterLabel) : strings.sections.karne}>
      <div className="page-head">
        <h1 className="page-title">
          {t.title}
          {data && <span className="mobile-only"> · {data.quarterLabel}</span>}
        </h1>
        {data && <p className="small muted">{t.subtitle(data.organizationName)}</p>}
      </div>
      {body}
    </AppShell>
  )
}
