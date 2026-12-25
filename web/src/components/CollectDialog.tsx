import { useQueryClient } from '@tanstack/react-query'
import { useRef, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { collectLine, rereadIfStale } from '../api/collections'
import type { JobDetail, Money } from '../api/types'
import { formatMoney } from '../lib/format'
import { amountToInput, fromKurus, parseKurus, toKurus } from '../lib/money'
import { formatPeriod } from '../lib/period'
import { strings } from '../strings.tr'
import { useModalDialog } from './useModalDialog'

const t = strings.collections
const NOTE_MAX = 500

export interface CollectTarget {
  jobId: string
  jobNumber: string
  jobTitle: string
  jobVersion: number
  lineId: string
  period: string
  amount: Money
}

type Field = 'collectedOn' | 'amount' | 'note'
type Errors = Partial<Record<Field, string>>
const fields: Field[] = ['collectedOn', 'amount', 'note']

/**
 * S-3…S-5 (spec 0006): the day the money came in, the amount and a note. A smaller amount shows what
 * will be left waiting; the server decides and does the split (BR-13).
 */
export function CollectDialog({
  line: opened,
  today,
  onCollected,
  onClose,
}: {
  line: CollectTarget
  /** The organization's day, from the server. */
  today: string
  onCollected: (job: JobDetail, amount: Money) => void
  onClose: () => void
}) {
  // The amount and the version are those of the opening: when the lines are read again meanwhile, an
  // old amount must end in a 409, not be saved over the change (spec 0005, R-9).
  const [line] = useState(opened)
  const date = useRef<HTMLInputElement>(null)
  const amountInput = useRef<HTMLInputElement>(null)
  const noteInput = useRef<HTMLTextAreaElement>(null)
  const { dialogProps, dismiss, leave } = useModalDialog(date, onClose)
  const queryClient = useQueryClient()
  const [collectedOn, setCollectedOn] = useState(today)
  const [amount, setAmount] = useState(amountToInput(line.amount))
  const [note, setNote] = useState('')
  const [errors, setErrors] = useState<Errors>({})
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const parsed = parseKurus(amount)
  const whole = toKurus(line.amount)
  const month = formatPeriod(line.period)
  const rest = parsed.ok && parsed.kurus < whole ? whole - parsed.kurus : null

  const check = (): Errors => {
    const found: Errors = {}
    if (!collectedOn) found.collectedOn = t.dateRequired
    else if (collectedOn > today) found.collectedOn = t.dateInFuture
    if (!parsed.ok) found.amount = strings.jobForm.amountErrors[parsed.reason]
    else if (parsed.kurus > whole) found.amount = t.amountAboveLine(formatMoney(line.amount))
    if (note.trim().length > NOTE_MAX) found.note = t.noteTooLong
    return found
  }

  const show = (found: Errors) => {
    setErrors(found)
    const first = fields.find((field) => found[field])
    if (first) ({ collectedOn: date, amount: amountInput, note: noteInput })[first].current?.focus()
    return first !== undefined
  }

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    setFailure(null)
    if (show(check()) || !parsed.ok) return
    setBusy(true)
    try {
      const job = await collectLine(line.jobId, line.lineId, {
        version: line.jobVersion,
        collectedOn,
        amount: parsed.wire,
        note: note.trim() || null,
      })
      leave()
      onCollected(job, parsed.wire)
    } catch (error) {
      const refused = error instanceof ApiError ? error : null
      const found: Errors = {}
      for (const field of fields) {
        const message = refused?.fields[field]?.[0]
        if (message) found[field] = message
      }
      setBusy(false)
      if (show(found)) return
      if (refused?.status === 409) setFailure(refused.detail ?? t.failed)
      else setFailure(refused?.status === 404 ? t.lineMissing : t.failed)
      // The disabled button lost the focus.
      date.current?.focus()
      rereadIfStale(queryClient, error)
    }
  }

  // A field that is being corrected no longer shows the refusal of its earlier value.
  const edited = (field: Field) => setErrors((now) => ({ ...now, [field]: undefined }))

  const count = fields.filter((field) => errors[field]).length
  const invalid = (field: Field, hint?: string) => ({
    'aria-invalid': errors[field] ? true : undefined,
    'aria-describedby': errors[field] ? `collect-${field}-error` : hint,
  })
  const message = (field: Field) =>
    errors[field] && (
      <span id={`collect-${field}-error`} className="field-error">
        {errors[field]}
      </span>
    )

  return (
    <dialog
      {...dialogProps}
      className="dialog"
      aria-labelledby="collect-title"
      aria-describedby="collect-body"
    >
      <form noValidate onSubmit={(e) => void submit(e)} className="dialog-form">
        <h2 id="collect-title" className="dialog-title">
          {t.dialogTitle}
        </h2>
        <p id="collect-body" className="muted small">
          {t.dialogLine(line.jobNumber, line.jobTitle, month, formatMoney(line.amount))}
        </p>
        {(failure ?? (count > 0 && t.summary(count))) && (
          <div role="alert" className="alert alert-error">
            {failure ?? t.summary(count)}
          </div>
        )}
        <div className="field">
          <label htmlFor="collect-date">{t.collectedOn}</label>
          <input
            ref={date}
            id="collect-date"
            type="date"
            max={today}
            value={collectedOn}
            onChange={(e) => {
              setCollectedOn(e.target.value)
              edited('collectedOn')
            }}
            {...invalid('collectedOn')}
          />
          {message('collectedOn')}
        </div>
        <div className="field">
          <label htmlFor="collect-amount">{t.amount}</label>
          <input
            ref={amountInput}
            id="collect-amount"
            type="text"
            inputMode="decimal"
            className="input-amount"
            value={amount}
            onChange={(e) => {
              setAmount(e.target.value)
              edited('amount')
            }}
            {...invalid('amount', rest === null ? 'collect-amount-hint' : undefined)}
          />
          {message('amount')}
          {!errors.amount && rest === null && (
            <span id="collect-amount-hint" className="field-hint">
              {t.amountHint}
            </span>
          )}
        </div>
        <div className="field">
          <label htmlFor="collect-note">{t.note}</label>
          <textarea
            ref={noteInput}
            id="collect-note"
            rows={2}
            value={note}
            onChange={(e) => {
              setNote(e.target.value)
              edited('note')
            }}
            {...invalid('note')}
          />
          {message('note')}
        </div>
        <div role="status">
          {parsed.ok && rest !== null && (
            <div className="alert alert-info split-preview">
              <p className="strong">{t.splitTitle}</p>
              <p className="split-preview-row">
                <span>{t.splitCollected}</span> <strong>{formatMoney(parsed.wire)}</strong>
              </p>
              <p className="split-preview-row">
                <span>{t.splitRest(month)}</span> <strong>{formatMoney(fromKurus(rest))}</strong>
              </p>
            </div>
          )}
        </div>
        <div className="actions">
          <button type="submit" className="button-primary" disabled={busy}>
            {t.save}
          </button>
          <button type="button" className="button-secondary button-tall" onClick={dismiss}>
            {t.dismiss}
          </button>
        </div>
      </form>
    </dialog>
  )
}
