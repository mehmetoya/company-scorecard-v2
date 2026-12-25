import { useRef, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { formatDate, formatMoney } from '../lib/format'
import { strings } from '../strings.tr'
import type { PublicQuote } from './publicApi'

const t = strings.publicQuote
const NAME_MAX = 200

/** S-4 (BR-16): what is being approved, by whom, and that it is an order confirmation, no e-signature. */
export function ApproveStep({
  quote,
  name,
  onName,
  onApprove,
  onBack,
}: {
  quote: PublicQuote
  name: string
  onName: (name: string) => void
  /** Throws only for what this step has to say itself: a field error or an unexpected failure. */
  onApprove: () => Promise<void>
  onBack: () => void
}) {
  const input = useRef<HTMLInputElement>(null)
  const [error, setError] = useState<string>()
  const [failed, setFailed] = useState(false)
  const [busy, setBusy] = useState(false)

  const refuse = (message: string) => {
    setError(message)
    input.current?.focus()
  }

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    setError(undefined)
    setFailed(false)
    if (name.trim() === '') return refuse(t.nameRequired)
    if (name.trim().length > NAME_MAX) return refuse(t.nameTooLong)
    setBusy(true)
    try {
      await onApprove()
    } catch (caught) {
      const field = caught instanceof ApiError ? caught.fields.name?.[0] : undefined
      if (field) refuse(field)
      else setFailed(true)
    }
    setBusy(false)
  }

  const summary: [string, string][] = [
    [t.quote, quote.number],
    [t.revision, `R${quote.revision}`],
    [t.amountVat, formatMoney(quote.amount)],
    [t.validUntil, formatDate(quote.validUntil)],
  ]

  return (
    <>
      <section className="public-card" aria-labelledby="summary-title">
        <p id="summary-title" className="public-sub">
          {t.summary}
        </p>
        <div className="public-quote-title">{quote.title}</div>
        <dl className="kv">
          {summary.map(([label, value]) => (
            <div key={label} className="public-row">
              <dt>{label}</dt>
              <dd>{value}</dd>
            </div>
          ))}
        </dl>
      </section>
      <form noValidate className="public-card" onSubmit={(e) => void submit(e)}>
        <div className="field">
          <label htmlFor="approver-name">{t.name}</label>
          <input
            ref={input}
            id="approver-name"
            type="text"
            autoComplete="name"
            required
            readOnly={busy}
            value={name}
            aria-invalid={error !== undefined}
            aria-describedby={error ? 'approver-error approver-hint' : 'approver-hint'}
            onChange={(e) => onName(e.target.value)}
          />
          {error && (
            <span id="approver-error" className="field-error">
              {error}
            </span>
          )}
          <span id="approver-hint" className="field-hint">
            {t.nameHint}
          </span>
        </div>
        <div id="approval-terms" className="alert alert-info">
          {t.terms}
        </div>
        {failed && (
          <div role="alert" className="alert alert-error">
            {t.approveFailed}
          </div>
        )}
        {/* Not disabled: that would drop the keyboard focus while sending; submit() refuses instead. */}
        <button
          type="submit"
          className="button-primary button-block"
          aria-disabled={busy ? true : undefined}
          aria-describedby="approval-terms"
        >
          {t.confirm}
        </button>
        <button
          type="button"
          className="button-secondary button-tall button-block"
          aria-disabled={busy ? true : undefined}
          onClick={() => {
            if (!busy) onBack()
          }}
        >
          {t.back}
        </button>
      </form>
    </>
  )
}
