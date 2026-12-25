import { useEffect, useRef, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { closeQuote } from '../api/quotes'
import type { LossReason, QuoteDetail, QuoteOutcome } from '../api/types'
import { formatMoney } from '../lib/format'
import { strings } from '../strings.tr'

const t = strings.closeDialog
const reasons: LossReason[] = ['Price', 'Competitor', 'Timing', 'Other']

/**
 * S-5. A native modal dialog (plan 0003, R-8): focus moves in when it opens, Esc and Vazgeç close
 * it, and the caller puts focus back on its Sonuçlandır button (onClose). The dialog leaves the
 * modal state before onClose runs: while it is modal the rest of the page is inert and the browser
 * ignores focus() there (VERIFY round 1, M-1).
 */
export function CloseQuoteDialog({
  quote,
  onClose,
  onClosed,
}: {
  quote: QuoteDetail
  onClose: () => void
  onClosed: (closed: QuoteDetail) => void
}) {
  const dialog = useRef<HTMLDialogElement>(null)
  const firstChoice = useRef<HTMLInputElement>(null)
  const [outcome, setOutcome] = useState<QuoteOutcome | null>(null)
  const [reason, setReason] = useState<LossReason | ''>('')
  const [errors, setErrors] = useState<{ outcome?: string; reason?: string }>({})
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const sent = quote.status === 'Sent' || quote.status === 'InRevision'
  const current = quote.revisions.at(-1)

  useEffect(() => {
    const element = dialog.current
    if (!element) return
    // jsdom has no showModal; the open attribute shows the same dialog there.
    if (!element.open) {
      if (typeof element.showModal === 'function') element.showModal()
      else element.setAttribute('open', '')
    }
    firstChoice.current?.focus()
    return () => {
      if (typeof element.close === 'function' && element.open) element.close()
      else element.removeAttribute('open')
    }
  }, [])

  const dismiss = () => {
    const element = dialog.current
    if (element?.open) {
      if (typeof element.close === 'function') element.close()
      else element.removeAttribute('open')
    }
    onClose()
  }

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    const next: { outcome?: string; reason?: string } = {}
    if (!outcome) next.outcome = t.outcomeRequired
    if (outcome === 'Lost' && !reason) next.reason = t.reasonRequired
    setErrors(next)
    if (next.outcome || next.reason || !outcome) return
    setBusy(true)
    setFailure(null)
    try {
      const closed = await closeQuote(
        quote.id,
        quote.version,
        outcome,
        outcome === 'Lost' ? (reason as LossReason) : null,
      )
      onClosed(closed)
    } catch (error) {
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
      ref={dialog}
      className="dialog"
      aria-labelledby="close-title"
      aria-describedby="close-body"
      onCancel={(e) => {
        e.preventDefault()
        dismiss()
      }}
      onKeyDown={(e) => {
        if (e.key === 'Escape') {
          e.preventDefault()
          dismiss()
        }
      }}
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
          <button type="submit" className="button-primary" disabled={busy}>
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
