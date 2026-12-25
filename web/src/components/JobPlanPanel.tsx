import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../api/client'
import { cancelJob, completeJob, endJob, getJob, jobKeys } from '../api/jobs'
import { shownData } from '../api/shownData'
import type { JobDetail, JobStatus, RevenueLineStatus } from '../api/types'
import { contractLabel } from '../lib/allocation'
import { formatExact } from '../lib/money'
import { formatPeriod } from '../lib/period'
import { strings } from '../strings.tr'
import { ConfirmDialog } from './ConfirmDialog'
import { EndJobDialog } from './EndJobDialog'

const t = strings.jobs
const d = strings.jobDialogs

/** The status is read as text, never by colour alone (spec 0005, Accessibility). */
export function JobStatusBadge({ status }: { status: JobStatus }) {
  return <span className={`status status-${status.toLowerCase()}`}>{t.statuses[status]}</span>
}

function LineStatusBadge({ status }: { status: RevenueLineStatus }) {
  return <span className={`status status-${status.toLowerCase()}`}>{t.lineStatuses[status]}</span>
}

function PlanTable({ job }: { job: JobDetail }) {
  return (
    <div className="plan-scroll">
      <table className="plan-table">
        <caption className="visually-hidden">{t.planCaption}</caption>
        <thead>
          <tr>
            <th scope="col">{t.colMonth}</th>
            <th scope="col" className="num">
              {t.colAmount}
            </th>
            <th scope="col">{t.colStatus}</th>
          </tr>
        </thead>
        <tbody>
          {job.lines.map((line) => (
            <tr key={line.id}>
              <td>{formatPeriod(line.period)}</td>
              <td className="num">{formatExact(line.amount)}</td>
              <td>
                <LineStatusBadge status={line.status} />
              </td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <th scope="row">{t.total}</th>
            <td className="num">{formatExact(job.planTotal)}</td>
            <td />
          </tr>
        </tfoot>
      </table>
    </div>
  )
}

/**
 * Which dialog is open, the button that opened it (it gets focus back on Vazgeç), and the job as it
 * was then: the panel may read the job again meanwhile, and what the owner confirms is that one (R-9).
 */
interface OpenDialog {
  job: JobDetail
  which: 'end' | 'complete' | 'cancel'
  trigger: HTMLButtonElement
}

/** The selected job's revenue plan (S-1); the owner's buttons act on an active job only (R-8). */
export function JobPlanPanel({ id, canWrite }: { id: string; canWrite: boolean }) {
  const queryClient = useQueryClient()
  const query = useQuery({ queryKey: jobKeys.detail(id), queryFn: () => getJob(id), staleTime: 0 })
  const title = useRef<HTMLHeadingElement>(null)
  const [dialog, setDialog] = useState<OpenDialog | null>(null)

  if (query.isPending)
    return (
      <p id="plan-title" role="status" className="panel-text">
        {t.planLoading}
      </p>
    )
  // A failed refetch keeps the plan it had: an open dialog and the month chosen in it stay.
  const job = shownData(query)
  if (!job)
    return (
      <p id="plan-title" role="alert" className="panel-text">
        {query.error instanceof ApiError && query.error.status === 404 ? t.notFound : t.planFailed}
      </p>
    )
  const active = job.status === 'Active'
  const running = job.allocation === 'OpenEnded' && job.endMonth === null
  const blocked = running || job.lines.some((line) => line.status === 'Waiting')

  const close = () => {
    setDialog(null)
    dialog?.trigger.focus()
  }
  const save = async (change: Promise<JobDetail>) => {
    queryClient.setQueryData(jobKeys.detail(id), await change)
    void queryClient.invalidateQueries({ queryKey: jobKeys.all })
  }
  // The button that opened the dialog may be gone after the change, so the panel's title takes focus.
  const done = () => {
    setDialog(null)
    title.current?.focus()
  }

  return (
    <>
      <h2 id="plan-title" ref={title} tabIndex={-1} className="chain-title">
        {t.planTitle(job.number)}
      </h2>
      <p className="chain-sub">
        {[
          job.title,
          job.customerTitle,
          ...(job.quoteNumber ? [t.fromQuote(job.quoteNumber)] : []),
          t.contract(contractLabel(job)),
        ].join(' · ')}
      </p>
      <PlanTable job={job} />
      {job.lines.length === 0 && <p className="panel-text">{t.noLines}</p>}
      {job.status === 'Cancelled' && <p className="chain-foot">{t.cancelledNote}</p>}
      {canWrite && active && (
        <>
          <div className="actions">
            <Link to={`/isler/${job.id}/plan`} className="button-secondary button-tall">
              {t.editPlan}
            </Link>
            {running && (
              <button
                type="button"
                className="button-secondary button-tall"
                onClick={(e) => setDialog({ job, which: 'end', trigger: e.currentTarget })}
              >
                {t.end}
              </button>
            )}
            <button
              type="button"
              className="button-secondary button-tall"
              disabled={blocked}
              aria-describedby={blocked ? 'complete-blocked' : undefined}
              onClick={(e) => setDialog({ job, which: 'complete', trigger: e.currentTarget })}
            >
              {t.complete}
            </button>
            <button
              type="button"
              className="button-secondary button-tall"
              onClick={(e) => setDialog({ job, which: 'cancel', trigger: e.currentTarget })}
            >
              {t.cancel}
            </button>
          </div>
          {blocked && (
            <p id="complete-blocked" className="chain-foot">
              {running ? t.completeBlockedOpenEnded : t.completeBlocked}
            </p>
          )}
        </>
      )}
      {!canWrite && <p className="chain-foot">{t.readOnly}</p>}
      {dialog?.which === 'end' && (
        <EndJobDialog
          job={dialog.job}
          onSubmit={(lastMonth) => save(endJob(dialog.job.id, dialog.job.version, lastMonth))}
          onDone={done}
          onClose={close}
        />
      )}
      {dialog?.which === 'complete' && (
        <ConfirmDialog
          title={d.completeTitle}
          body={d.completeBody}
          submitLabel={d.completeSubmit}
          dismissLabel={d.dismiss}
          failed={d.completeFailed}
          onConfirm={() => save(completeJob(dialog.job.id, dialog.job.version))}
          onDone={done}
          onClose={close}
        />
      )}
      {dialog?.which === 'cancel' && (
        <ConfirmDialog
          title={d.cancelTitle}
          body={d.cancelBody}
          submitLabel={d.cancelSubmit}
          dismissLabel={d.dismiss}
          failed={d.cancelFailed}
          onConfirm={() => save(cancelJob(dialog.job.id, dialog.job.version))}
          onDone={done}
          onClose={close}
        />
      )}
    </>
  )
}
