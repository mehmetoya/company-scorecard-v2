import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../api/client'
import { rereadIfStale, storeJob, undoCollection } from '../api/collections'
import { cancelJob, completeJob, endJob, getJob, jobKeys } from '../api/jobs'
import { shownData } from '../api/shownData'
import type { JobDetail, JobLine, JobStatus } from '../api/types'
import { useMe } from '../auth/AuthProvider'
import { contractLabel } from '../lib/allocation'
import { formatExact } from '../lib/money'
import { formatPeriod } from '../lib/period'
import { canCollect } from '../sections'
import { strings } from '../strings.tr'
import { CollectDialog } from './CollectDialog'
import { ConfirmDialog } from './ConfirmDialog'
import { EndJobDialog } from './EndJobDialog'
import { LineStatus } from './LineStatus'
import { loadFailedText } from './LoadFailed'
import { StaleNotice } from './StaleNotice'
import { useKeptFocus } from './useKeptFocus'

const t = strings.jobs
const d = strings.jobDialogs
const c = strings.collections

/** The status is read as text, never by colour alone (spec 0005, Accessibility). */
export function JobStatusBadge({ status }: { status: JobStatus }) {
  return <span className={`status status-${status.toLowerCase()}`}>{t.statuses[status]}</span>
}

const lineName = (line: JobLine) => c.line(formatPeriod(line.period), formatExact(line.amount))

function PlanTable({
  job,
  onLine,
}: {
  job: JobDetail
  /** Collects a waiting line or undoes a collected one (spec 0006); absent for a reader or a closed job. */
  onLine: ((line: JobLine, trigger: HTMLButtonElement) => void) | undefined
}) {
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
            {onLine && <th scope="col">{c.colAction}</th>}
          </tr>
        </thead>
        <tbody>
          {job.lines.map((line) => (
            <tr key={line.id}>
              <td>
                {formatPeriod(line.period)}
                {line.isRemainder && <div className="row-sub">{c.remainder}</div>}
              </td>
              <td className="num">{formatExact(line.amount)}</td>
              <td>
                <LineStatus line={line} />
              </td>
              {onLine && (
                <td>
                  <button
                    type="button"
                    className={`button-secondary button-tall${line.status === 'Waiting' ? '' : ' button-line'}`}
                    aria-label={(line.status === 'Waiting' ? c.collectLabel : c.undoLabel)(
                      lineName(line),
                    )}
                    onClick={(e) => onLine(line, e.currentTarget)}
                  >
                    {line.status === 'Waiting' ? c.collect : c.undo}
                  </button>
                </td>
              )}
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <th scope="row">{t.total}</th>
            <td className="num">{formatExact(job.planTotal)}</td>
            <td colSpan={onLine ? 2 : 1} />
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
  which: 'end' | 'complete' | 'cancel' | 'collect' | 'undo'
  trigger: HTMLButtonElement
  /** The line a collection or its undoing is about. */
  line?: JobLine
}

/**
 * The selected job's revenue plan (S-1); the owner's buttons act on an active job only (R-8). The
 * owner and Finance also collect its lines and undo that (spec 0006, S-6).
 */
export function JobPlanPanel({ id, canWrite }: { id: string; canWrite: boolean }) {
  const queryClient = useQueryClient()
  const mayCollect = canCollect(useMe().role)
  const query = useQuery({ queryKey: jobKeys.detail(id), queryFn: () => getJob(id), staleTime: 0 })
  const title = useRef<HTMLHeadingElement>(null)
  useKeptFocus(title)
  const [dialog, setDialog] = useState<OpenDialog | null>(null)

  if (query.isPending)
    return (
      <p id="plan-title" role="status" className="panel-text">
        {t.planLoading}
      </p>
    )
  // A failed refetch keeps the plan it had: an open dialog and the month chosen in it stay.
  const job = shownData(query)
  if (!job) {
    // The dialog was about a job that is gone; the next read must not bring it back (B-40).
    if (dialog) setDialog(null)
    return (
      <p id="plan-title" ref={title} role="alert" tabIndex={-1} className="panel-text">
        {query.error instanceof ApiError && query.error.status === 404
          ? t.notFound
          : loadFailedText(t.planFailed, query.error)}
      </p>
    )
  }
  const active = job.status === 'Active'
  const running = job.allocation === 'OpenEnded' && job.endMonth === null
  const blocked = running || job.lines.some((line) => line.status === 'Waiting')

  const close = () => {
    setDialog(null)
    const trigger = dialog?.trigger
    // The job may have been read again meanwhile: its button can be gone, or disabled.
    ;(trigger?.isConnected && !trigger.disabled ? trigger : title.current)?.focus()
  }
  const save = async (change: Promise<JobDetail>) => {
    try {
      storeJob(queryClient, await change)
    } catch (error) {
      rereadIfStale(queryClient, error)
      throw error
    }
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
      <StaleNotice query={query} what="record" />
      <p className="chain-sub">
        {[
          job.title,
          job.customerTitle,
          ...(job.quoteNumber ? [t.fromQuote(job.quoteNumber)] : []),
          t.contract(contractLabel(job)),
        ].join(' · ')}
      </p>
      <PlanTable
        job={job}
        onLine={
          mayCollect && active
            ? (line, trigger) =>
                setDialog({
                  job,
                  which: line.status === 'Waiting' ? 'collect' : 'undo',
                  trigger,
                  line,
                })
            : undefined
        }
      />
      {job.lines.length === 0 && <p className="panel-text">{t.noLines}</p>}
      {mayCollect && active && job.lines.some((l) => l.status === 'Collected' || l.isRemainder) && (
        <p className="chain-foot">{c.splitNote}</p>
      )}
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
      {dialog?.which === 'collect' && dialog.line && (
        <CollectDialog
          line={{
            jobId: dialog.job.id,
            jobNumber: dialog.job.number,
            jobTitle: dialog.job.title,
            jobVersion: dialog.job.version,
            lineId: dialog.line.id,
            period: dialog.line.period,
            amount: dialog.line.amount,
          }}
          today={job.today}
          onCollected={(changed) => {
            storeJob(queryClient, changed)
            done()
          }}
          onClose={close}
        />
      )}
      {dialog?.which === 'undo' && dialog.line && (
        <ConfirmDialog
          title={c.undoTitle}
          body={c.undoBody(lineName(dialog.line))}
          submitLabel={c.undoSubmit}
          dismissLabel={c.dismiss}
          failed={c.undoFailed}
          missing={c.lineMissing}
          onConfirm={() =>
            save(undoCollection(dialog.job.id, dialog.line?.id ?? '', dialog.job.version))
          }
          onDone={done}
          onClose={close}
        />
      )}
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
