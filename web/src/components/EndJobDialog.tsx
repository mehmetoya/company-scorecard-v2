import { useRef, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import type { JobDetail } from '../api/types'
import { MAX_MONTHS } from '../lib/allocation'
import { addMonths, currentPeriod } from '../lib/period'
import { strings } from '../strings.tr'
import { MonthSelect } from './MonthSelect'
import { useModalDialog } from './useModalDialog'

const t = strings.jobDialogs

/** Spec 0005, R-5: an open-ended job gets its last month, once. */
export function EndJobDialog({
  job,
  onSubmit,
  onDone,
  onClose,
}: {
  job: JobDetail
  onSubmit: (lastMonth: string) => Promise<void>
  onDone: () => void
  onClose: () => void
}) {
  const month = useRef<HTMLSelectElement>(null)
  const { dialogProps, dismiss, leave } = useModalDialog(month, onClose)
  const now = currentPeriod()
  const [lastMonth, setLastMonth] = useState(job.firstMonth > now ? job.firstMonth : now)
  const [error, setError] = useState<string>()
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    setBusy(true)
    setError(undefined)
    setFailure(null)
    try {
      await onSubmit(lastMonth)
      leave()
      onDone()
    } catch (caught) {
      const refused = caught instanceof ApiError ? caught : null
      const field = refused?.fields.lastMonth?.[0]
      if (field) {
        setError(field)
        month.current?.focus()
      } else setFailure(refused?.status === 409 ? (refused.detail ?? t.endFailed) : t.endFailed)
      setBusy(false)
    }
  }

  return (
    <dialog
      {...dialogProps}
      className="dialog"
      aria-labelledby="end-title"
      aria-describedby="end-body"
    >
      <form noValidate onSubmit={(e) => void submit(e)} className="dialog-form">
        <h2 id="end-title" className="dialog-title">
          {t.endTitle}
        </h2>
        <p id="end-body" className="muted small">
          {t.endBody}
        </p>
        {failure && (
          <div role="alert" className="alert alert-error">
            {failure}
          </div>
        )}
        <MonthSelect
          id="end-last-month"
          label={strings.allocation.lastMonth}
          value={lastMonth}
          from={job.firstMonth}
          to={addMonths(now, MAX_MONTHS)}
          error={error}
          selectRef={month}
          onChange={setLastMonth}
        />
        <div className="actions">
          <button type="submit" className="button-primary" aria-disabled={busy ? true : undefined}>
            {t.endSubmit}
          </button>
          <button type="button" className="button-secondary button-tall" onClick={dismiss}>
            {t.dismiss}
          </button>
        </div>
      </form>
    </dialog>
  )
}
