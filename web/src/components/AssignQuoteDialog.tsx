import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { assignQuote, getAssignees, quoteKeys, rereadQuoteIfStale } from '../api/quotes'
import type { QuoteDetail } from '../api/types'
import { strings } from '../strings.tr'
import { useModalDialog } from './useModalDialog'

const t = strings.assignDialog

/**
 * S-3, S-4 (spec 0004, R-4): the Owner hands an open quote to another Owner or Sales user of the
 * organization. The dialog has left the modal state before either callback runs, so the caller can
 * put focus back on its button.
 */
export function AssignQuoteDialog({
  quote: opened,
  onClose,
  onAssigned,
}: {
  quote: QuoteDetail
  onClose: () => void
  onAssigned: (assigned: QuoteDetail) => void
}) {
  // As in CloseQuoteDialog: the quote handed over is the one of the opening, with its version; a quote
  // that was read again meanwhile must end in a 409 (spec 0005, R-9).
  const [quote] = useState(opened)
  const select = useRef<HTMLSelectElement>(null)
  const { dialogProps, dismiss, leave } = useModalDialog(select, onClose)
  const assignees = useQuery({ queryKey: quoteKeys.assignees, queryFn: getAssignees })
  const [userId, setUserId] = useState('')
  const [fieldError, setFieldError] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const queryClient = useQueryClient()
  const others = (assignees.data ?? []).filter((a) => a.id !== quote.responsibleUserId)

  const nobody = assignees.data !== undefined && others.length === 0

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    setFailure(null)
    setFieldError(userId ? null : t.required)
    if (!userId) return select.current?.focus()
    setBusy(true)
    try {
      const assigned = await assignQuote(quote.id, quote.version, userId)
      leave()
      onAssigned(assigned)
    } catch (error) {
      rereadQuoteIfStale(queryClient, error)
      const refused = error instanceof ApiError ? error.fields.userId?.[0] : undefined
      if (refused) {
        setFieldError(refused)
        select.current?.focus()
      } else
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
      aria-labelledby="assign-title"
      aria-describedby={quote.approvalLink ? 'assign-body assign-link' : 'assign-body'}
    >
      <form noValidate onSubmit={(e) => void submit(e)} className="dialog-form">
        <h2 id="assign-title" className="dialog-title">
          {t.title}
        </h2>
        <p id="assign-body" className="muted small">
          {t.body(quote.number, quote.title, quote.responsibleName)}
        </p>
        {quote.approvalLink && (
          <p id="assign-link" className="small">
            {t.linkNote(quote.approvalLink.createdByName)}
          </p>
        )}
        {failure && (
          <div role="alert" className="alert alert-error">
            {failure}
          </div>
        )}
        {assignees.isError && (
          <div role="alert" className="alert alert-error">
            <p className="alert-text">{t.loadFailed}</p>
            <button
              type="button"
              className="button-secondary button-tall"
              onClick={() => void assignees.refetch()}
            >
              {strings.loadFailed.retry}
            </button>
          </div>
        )}
        <div className="field">
          <label htmlFor="assignee">{t.label}</label>
          <select
            ref={select}
            id="assignee"
            value={userId}
            onChange={(e) => setUserId(e.target.value)}
            aria-invalid={fieldError ? true : undefined}
            aria-describedby={
              fieldError
                ? 'assignee-error assignee-hint'
                : nobody
                  ? 'assignee-nobody assignee-hint'
                  : 'assignee-hint'
            }
          >
            <option value="">{assignees.isPending ? t.loading : t.placeholder}</option>
            {others.map((a) => (
              <option key={a.id} value={a.id}>
                {t.option(a.name, strings.roles[a.role])}
              </option>
            ))}
          </select>
          {fieldError && (
            <span id="assignee-error" className="field-error">
              {fieldError}
            </span>
          )}
          <span id="assignee-nobody" role="status" className="field-hint strong">
            {nobody && t.nobody}
          </span>
          <span id="assignee-hint" className="field-hint">
            {t.hint}
          </span>
        </div>
        <div className="actions">
          <button
            type="submit"
            className="button-primary"
            // Nothing to save, for as long as the dialog is open.
            disabled={nobody}
            aria-disabled={busy ? true : undefined}
          >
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
