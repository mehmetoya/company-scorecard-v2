import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { ApiError, SessionExpiredError } from '../api/client'
import { collectionKey, getCollections, storeJob } from '../api/collections'
import { shownData } from '../api/shownData'
import type { CollectionItem, CollectionList, CollectionView } from '../api/types'
import { useMe } from '../auth/AuthProvider'
import { AppShell } from '../components/AppShell'
import { CollectDialog } from '../components/CollectDialog'
import { JobsTabs } from '../components/JobsTabs'
import { LineStatus } from '../components/LineStatus'
import { StaleNotice } from '../components/StaleNotice'
import { formatMoney } from '../lib/format'
import { formatPeriod } from '../lib/period'
import { canCollect } from '../sections'
import { strings } from '../strings.tr'

const t = strings.collections

const slugs: Record<CollectionView, string> = {
  overdue: 'geciken',
  thisMonth: 'bu-ay',
  upcoming: 'gelecek',
  collected: 'tahsil-edilen',
}
const views = Object.keys(slugs) as CollectionView[]

function LineTable({
  view,
  list,
  onCollect,
}: {
  view: CollectionView
  list: CollectionList
  /** Absent for a reader, and where nothing waits. */
  onCollect: ((line: CollectionItem, trigger: HTMLButtonElement) => void) | undefined
}) {
  return (
    <div className="table-box">
      <table className="quote-table">
        <caption>{t.views[view].caption}</caption>
        <thead>
          <tr>
            <th scope="col">{t.colJob}</th>
            <th scope="col">{t.colCustomer}</th>
            <th scope="col">{t.colMonth}</th>
            <th scope="col" className="num">
              {t.colAmount}
            </th>
            <th scope="col">{t.colStatus}</th>
            {onCollect && <th scope="col">{t.colAction}</th>}
          </tr>
        </thead>
        <tbody>
          {list.items.map((line) => (
            <tr key={line.lineId}>
              <td>
                <Link to={`/isler?is=${line.jobId}`} className="row-title row-title-link">
                  {line.jobTitle}
                </Link>
                <div className="row-sub">{line.jobNumber}</div>
              </td>
              <td>{line.customerTitle}</td>
              <td>
                {formatPeriod(line.period)}
                {line.isRemainder && <div className="row-sub">{t.remainder}</div>}
              </td>
              <td className="num strong">{formatMoney(line.amount)}</td>
              <td>
                <LineStatus line={line} />
              </td>
              {onCollect && (
                <td>
                  <button
                    type="button"
                    className="button-secondary button-tall"
                    aria-label={t.collectLabel(
                      `${line.jobNumber}, ${t.line(formatPeriod(line.period), formatMoney(line.amount))}`,
                    )}
                    onClick={(e) => onCollect(line, e.currentTarget)}
                  >
                    {t.collect}
                  </button>
                </td>
              )}
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <th scope="row" colSpan={3}>
              {t.total(list.count)}
            </th>
            <td className="num">{formatMoney(list.total)}</td>
            <td colSpan={onCollect ? 2 : 1} />
          </tr>
        </tfoot>
      </table>
    </div>
  )
}

/** S-1…S-5, S-7 (spec 0006): every job's revenue lines, by what is overdue, due, upcoming or collected. */
export function CollectionsPage() {
  const mayCollect = canCollect(useMe().role)
  const queryClient = useQueryClient()
  const [params, setParams] = useSearchParams()
  const view = views.find((v) => slugs[v] === params.get('gorunum')) ?? 'overdue'
  const query = useQuery({
    queryKey: collectionKey(view),
    queryFn: () => getCollections(view),
    staleTime: 0,
    gcTime: 0,
  })
  const title = useRef<HTMLHeadingElement>(null)
  const [open, setOpen] = useState<{
    view: CollectionView
    line: CollectionItem
    trigger: HTMLButtonElement
  } | null>(null)
  const data = shownData(query)
  // The Back button changed the filter, or the server refused the list: the dialog belonged to what
  // is gone, and must not come back by itself with the next read (B-40).
  if (open && (open.view !== view || !data)) setOpen(null)
  const [saved, setSaved] = useState<string | null>(null)

  let body
  if (query.isPending) {
    body = (
      <p role="status" className="small muted">
        {t.loading}
      </p>
    )
  } else if (!data) {
    const traceId = query.error instanceof ApiError ? query.error.traceId : undefined
    body =
      query.error instanceof SessionExpiredError ? null : (
        <div role="alert" className="panel panel-center panel-error">
          <h2 className="panel-title-sm">{t.errorTitle}</h2>
          <p className="panel-body">{strings.jobs.errorBody}</p>
          {traceId && (
            <p className="panel-body">
              {strings.jobs.supportCode} <code className="trace-id">{traceId}</code>
            </p>
          )}
          <button type="button" className="button-primary" onClick={() => void query.refetch()}>
            {strings.jobs.retry}
          </button>
        </div>
      )
  } else if (data.items.length === 0) {
    body = (
      <div className="panel panel-center">
        <h2 className="panel-title-sm">{t.views[view].emptyTitle}</h2>
        <p className="panel-body">{t.views[view].emptyBody}</p>
      </div>
    )
  } else {
    body = (
      <LineTable
        view={view}
        list={data}
        onCollect={
          mayCollect && view !== 'collected'
            ? (line, trigger) => {
                setSaved(null)
                setOpen({ view, line, trigger })
              }
            : undefined
        }
      />
    )
  }

  return (
    <AppShell title={strings.sections.isler}>
      <JobsTabs />
      <div className="page-head">
        <h1 ref={title} tabIndex={-1} className="page-title">
          {data
            ? t.headSummary(t.views[view].head, formatMoney(data.total), data.count)
            : t.headTitle}
        </h1>
        <p className="small muted">{t.headNote}</p>
      </div>
      <div role="group" aria-label={t.viewLabel} className="view-filter">
        {views.map((v) => (
          <button
            key={v}
            type="button"
            aria-pressed={v === view}
            onClick={() => {
              setSaved(null)
              setParams(v === 'overdue' ? {} : { gorunum: slugs[v] })
            }}
          >
            {t.views[v].name}
          </button>
        ))}
      </div>
      <div role="status">{saved && <p className="alert alert-info job-opened">{saved}</p>}</div>
      <StaleNotice query={query} what="list" />
      {body}
      {!mayCollect && <p className="small muted">{t.readOnly}</p>}
      {open && data && (
        <CollectDialog
          line={open.line}
          today={data.today}
          onCollected={(job, amount) => {
            storeJob(queryClient, job)
            setSaved(t.saved(job.number, formatMoney(amount)))
            setOpen(null)
            // The line leaves the list and its button with it, so the page's title takes focus.
            title.current?.focus()
          }}
          onClose={() => {
            setOpen(null)
            // The line may have left the list meanwhile, and its button with it.
            ;(open.trigger.isConnected ? open.trigger : title.current)?.focus()
          }}
        />
      )}
    </AppShell>
  )
}
