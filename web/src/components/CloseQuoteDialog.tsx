import { useQueryClient } from '@tanstack/react-query'
import { useRef, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { closeQuote, rereadQuoteIfStale } from '../api/quotes'
import type { LossReason, QuoteDetail, QuoteOutcome } from '../api/types'
import {
  allocationErrors,
  checkAllocation,
  defaultAllocation,
  toPlanInput,
  type AllocationErrors,
  type AllocationValues,
} from '../lib/allocation'
import { formatMoney } from '../lib/format'
import { strings } from '../strings.tr'
import { AllocationFields, PlanPreview } from './AllocationFields'
import { useModalDialog } from './useModalDialog'

const t = strings.closeDialog
const reasons: LossReason[] = ['Price', 'Competitor', 'Timing', 'Other']

/**
 * S-5. A native modal dialog (plan 0003, R-8; useModalDialog): focus moves in when it opens, Esc and
 * Vazgeç close it, and the caller puts focus back on its Sonuçlandır button (onClose).
 */
export function CloseQuoteDialog({
  quote: opened,
  onClose,
  onClosed,
}: {
  quote: QuoteDetail
  onClose: () => void
  onClosed: (closed: QuoteDetail) => void
}) {
  // The amount and the version the user decides on are those of the opening; the pipeline may read
  // the quote again meanwhile, and that must end in a 409 (spec 0005, R-9).
  const [quote] = useState(opened)
  const firstChoice = useRef<HTMLInputElement>(null)
  const { dialogProps, dismiss, leave } = useModalDialog(firstChoice, onClose)
  const [outcome, setOutcome] = useState<QuoteOutcome | null>(null)
  const [reason, setReason] = useState<LossReason | ''>('')
  const [errors, setErrors] = useState<{ outcome?: string; reason?: string }>({})
  // Spec 0005, R-2: null until the user touches it; the server then plans its own current month.
  const [allocation, setAllocation] = useState<AllocationValues | null>(null)
  const [planErrors, setPlanErrors] = useState<AllocationErrors>({})
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const queryClient = useQueryClient()
  const sent = quote.status === 'Sent' || quote.status === 'InRevision'
  const current = quote.revisions.at(-1)

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    const next: { outcome?: string; reason?: string } = {}
    if (!outcome) next.outcome = t.outcomeRequired
    if (outcome === 'Lost' && !reason) next.reason = t.reasonRequired
    const plan = outcome === 'Won' ? allocation : null
    const planFound = plan ? checkAllocation(plan) : {}
    setErrors(next)
    setPlanErrors(planFound)
    if (next.outcome || next.reason || !outcome || Object.keys(planFound).length > 0) return
    setBusy(true)
    setFailure(null)
    try {
      const closed = await closeQuote(
        quote.id,
        quote.version,
        outcome,
        outcome === 'Lost' ? (reason as LossReason) : null,
        plan ? toPlanInput(plan) : undefined,
      )
      leave()
      onClosed(closed)
    } catch (error) {
      rereadQuoteIfStale(queryClient, error)
      const refused = error instanceof ApiError ? allocationErrors(error.fields) : {}
      setPlanErrors(refused)
      if (Object.keys(refused).length === 0)
        setFailure(
          error instanceof ApiError && error.status === 409
            ? (error.detail ?? strings.quotes.changed)
            : t.failed,
        )
      setBusy(false)
    }
  }

  return (
    <dialog
      {...dialogProps}
      className="dialog"
      aria-labelledby="close-title"
      aria-describedby="close-body"
    >
      <form noValidate onSubmit={(e) => void submit(e)} className="dialog-form">
        <h2 id="close-title" className="dialog-title">
          {t.title}
        </h2>
        <p id="close-body" className="muted small">
          {t.body}
        </p>
        {failure && (
          <div role="alert" className="alert alert-error">
            {failure}
          </div>
        )}
        <fieldset
          className="choice"
          aria-invalid={errors.outcome ? true : undefined}
          aria-describedby={errors.outcome ? 'outcome-error' : undefined}
        >
          <legend>{t.outcome}</legend>
          {sent && current && (
            <label className="choice-item">
              <input
                ref={firstChoice}
                type="radio"
                name="outcome"
                checked={outcome === 'Won'}
                onChange={() => setOutcome('Won')}
              />
              {t.won(formatMoney(current.amount), current.number)}
            </label>
          )}
          {sent && (
            <label className="choice-item">
              <input
                type="radio"
                name="outcome"
                checked={outcome === 'Lost'}
                onChange={() => setOutcome('Lost')}
              />
              {t.lost}
            </label>
          )}
          <label className="choice-item">
            <input
              ref={sent ? undefined : firstChoice}
              type="radio"
              name="outcome"
              checked={outcome === 'Abandoned'}
              onChange={() => setOutcome('Abandoned')}
            />
            {t.abandoned}
          </label>
          {errors.outcome && (
            <span id="outcome-error" className="field-error">
              {errors.outcome}
            </span>
          )}
        </fieldset>
        {outcome === 'Won' && current && (
          <>
            <AllocationFields
              variant="select"
              idPrefix="won-plan"
              values={allocation ?? defaultAllocation()}
              errors={planErrors}
              onChange={(values) => {
                setAllocation(values)
                setPlanErrors({})
              }}
            />
            <PlanPreview values={allocation ?? defaultAllocation()} amount={current.amount} />
          </>
        )}
        {outcome === 'Lost' && (
          <div className="field">
            <label htmlFor="loss-reason">{t.reason}</label>
            <select
              id="loss-reason"
              value={reason}
              onChange={(e) => setReason(e.target.value as LossReason | '')}
              aria-invalid={errors.reason ? true : undefined}
              aria-describedby={errors.reason ? 'loss-reason-error' : undefined}
            >
              <option value="">{t.reasonPlaceholder}</option>
              {reasons.map((r) => (
                <option key={r} value={r}>
                  {strings.quotes.lossReasons[r]}
                </option>
              ))}
            </select>
            {errors.reason && (
              <span id="loss-reason-error" className="field-error">
                {errors.reason}
              </span>
            )}
          </div>
        )}
        <div className="actions">
          <button type="submit" className="button-primary" aria-disabled={busy ? true : undefined}>
            {t.submit}
          </button>
          <button type="button" className="button-secondary button-tall" onClick={dismiss}>
            {t.cancel}
          </button>
        </div>
      </form>
    </dialog>
  )
}
