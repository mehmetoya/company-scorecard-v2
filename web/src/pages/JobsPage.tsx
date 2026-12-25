import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { ApiError, SessionExpiredError } from '../api/client'
import { getJobs, jobKeys, type JobFilters } from '../api/jobs'
import { shownData } from '../api/shownData'
import type { JobRow, JobStatusFilter } from '../api/types'
import { useMe } from '../auth/AuthProvider'
import { AppShell } from '../components/AppShell'
import { JobPlanPanel, JobStatusBadge } from '../components/JobPlanPanel'
import { JobsTabs } from '../components/JobsTabs'
import { StaleNotice } from '../components/StaleNotice'
import { allocationLabel, contractLabel } from '../lib/allocation'
import { canWriteJobs } from '../sections'
import { strings } from '../strings.tr'

const t = strings.jobs

function Failed({ traceId, onRetry }: { traceId: string | undefined; onRetry: () => void }) {
  return (
    <div role="alert" className="panel panel-center panel-error">
      <h2 className="panel-title-sm">{t.errorTitle}</h2>
      <p className="panel-body">{t.errorBody}</p>
      {traceId && (
        <p className="panel-body">
          {t.supportCode} <code className="trace-id">{traceId}</code>
        </p>
      )}
      <button type="button" className="button-primary" onClick={onRetry}>
        {t.retry}
      </button>
    </div>
  )
}

function NewJobLink() {
  return (
    <Link to="/isler/yeni" className="button-primary">
      {t.newJob}
    </Link>
  )
}

function JobTable({
  items,
  selectedId,
  onSelect,
}: {
  items: JobRow[]
  selectedId: string | null
  onSelect: (id: string) => void
}) {
  return (
    <div className="table-box">
      <table className="quote-table">
        <caption>{t.caption}</caption>
        <thead>
          <tr>
            <th scope="col">{t.colJob}</th>
            <th scope="col">{t.colCustomer}</th>
            <th scope="col" className="num">
              {t.colContract}
            </th>
            <th scope="col">{t.colAllocation}</th>
            <th scope="col">{t.colStatus}</th>
          </tr>
        </thead>
        <tbody>
          {items.map((job) => (
            <tr key={job.id} className={job.id === selectedId ? 'row-selected' : undefined}>
              <td>
                <button
                  type="button"
                  className="row-title"
                  onClick={() => onSelect(job.id)}
                  aria-pressed={job.id === selectedId}
                >
                  {job.title}
                </button>
                <div className="row-sub">{job.number}</div>
              </td>
              <td>{job.customerTitle}</td>
              <td className="num strong">{contractLabel(job)}</td>
              <td>{allocationLabel(job)}</td>
              <td>
                <JobStatusBadge status={job.status} />
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

/** S-1, S-2, S-6, S-7 (spec 0005). */
export function JobsPage() {
  const canWrite = canWriteJobs(useMe().role)
  const [params, setParams] = useSearchParams()
  const [filters, setFilters] = useState<JobFilters>({ status: 'all', search: '' })
  const selectedId = params.get('is')
  const query = useQuery({
    queryKey: jobKeys.list(filters),
    queryFn: () => getJobs(filters),
    staleTime: 0,
    gcTime: 0,
    placeholderData: (previous) => previous,
  })
  const filtered = filters.status !== 'all' || filters.search !== ''
  const data = shownData(query)
  const none = data && data.items.length === 0 && !filtered

  let body
  if (query.isPending) {
    body = (
      <p role="status" className="small muted">
        {t.loading}
      </p>
    )
    // A failed refetch keeps the list it had, and with it the open plan and its dialog.
  } else if (!data) {
    body =
      query.error instanceof SessionExpiredError ? null : (
        <Failed
          traceId={query.error instanceof ApiError ? query.error.traceId : undefined}
          onRetry={() => void query.refetch()}
        />
      )
  } else if (none) {
    body = (
      <div className="panel panel-center">
        <h2 className="panel-title-sm">{t.emptyTitle}</h2>
        <p className="panel-body">{canWrite ? t.emptyBody : t.emptyBodyReader}</p>
        {canWrite && <NewJobLink />}
      </div>
    )
  } else {
    body = (
      <>
        <div className="toolbar">
          <div className="filters">
            <div className="field">
              <label htmlFor="filter-status">{t.filterStatus}</label>
              <select
                id="filter-status"
                value={filters.status}
                onChange={(e) =>
                  setFilters({ ...filters, status: e.target.value as JobStatusFilter })
                }
              >
                {(Object.keys(t.filters) as JobStatusFilter[]).map((status) => (
                  <option key={status} value={status}>
                    {t.filters[status]}
                  </option>
                ))}
              </select>
            </div>
            <div className="field">
              <label htmlFor="filter-search">{t.search}</label>
              <input
                id="filter-search"
                type="search"
                placeholder={t.searchPlaceholder}
                value={filters.search}
                onChange={(e) => setFilters({ ...filters, search: e.target.value })}
              />
            </div>
          </div>
          {canWrite && <NewJobLink />}
        </div>
        <div className="pipeline">
          <div className="pipeline-list">
            {data.items.length === 0 ? (
              <p className="panel panel-text">{t.noMatch}</p>
            ) : (
              <JobTable
                items={data.items}
                selectedId={selectedId}
                onSelect={(id) => setParams({ is: id })}
              />
            )}
          </div>
          <section className="panel pipeline-side pipeline-side-wide" aria-labelledby="plan-title">
            {selectedId ? (
              <JobPlanPanel key={selectedId} id={selectedId} canWrite={canWrite} />
            ) : (
              <p id="plan-title" className="panel-text">
                {t.selectHint}
              </p>
            )}
          </section>
        </div>
      </>
    )
  }

  return (
    <AppShell title={strings.sections.isler}>
      <JobsTabs />
      <div className="page-head">
        <h1 className="page-title">
          {data && !none ? t.headSummary(data.summary.activeCount) : t.headTitle}
        </h1>
        {data && !none && <p className="small muted">{t.headNote}</p>}
      </div>
      <StaleNotice query={query} what="list" />
      {body}
    </AppShell>
  )
}
