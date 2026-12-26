import { useQueryClient } from '@tanstack/react-query'
import { useRef, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { addCategory, expenseKeys } from '../api/expenses'
import type { ExpenseCategory } from '../api/types'
import { strings } from '../strings.tr'
import { useModalDialog } from './useModalDialog'

const t = strings.categoryDialog

/** S-4 (spec 0008, R-3): a new expense category; a name that exists is explained at the field. */
export function CategoryDialog({
  existing,
  onAdded,
  onClose,
}: {
  existing: ExpenseCategory[]
  onAdded: (category: ExpenseCategory) => void
  onClose: () => void
}) {
  const queryClient = useQueryClient()
  const input = useRef<HTMLInputElement>(null)
  const { dialogProps, dismiss, leave } = useModalDialog(input, onClose)
  const [name, setName] = useState('')
  const [error, setError] = useState<string>()
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    setFailure(null)
    if (!name.trim()) {
      setError(t.required)
      return
    }
    setBusy(true)
    setError(undefined)
    try {
      const added = await addCategory(name.trim())
      leave()
      onAdded(added)
    } catch (caught) {
      const refused = caught instanceof ApiError ? caught : null
      const field =
        refused?.fields.name?.[0] ?? (refused?.status === 409 ? refused.detail : undefined)
      // Someone else may have added it: read the list again, so the name can be chosen there.
      if (refused?.status === 409)
        void queryClient.invalidateQueries({ queryKey: expenseKeys.categories })
      if (field) setError(field)
      else setFailure(t.failed)
      setBusy(false)
    }
  }

  return (
    <dialog {...dialogProps} className="dialog" aria-labelledby="category-title">
      <form noValidate onSubmit={(e) => void submit(e)} className="dialog-form">
        <h2 id="category-title" className="dialog-title">
          {t.title}
        </h2>
        {failure && (
          <div role="alert" className="alert alert-error">
            {failure}
          </div>
        )}
        <div className="field">
          <label htmlFor="category-name">{t.name}</label>
          <input
            ref={input}
            id="category-name"
            value={name}
            onChange={(e) => setName(e.target.value)}
            aria-invalid={error ? true : undefined}
            aria-describedby={
              error ? 'category-name-error category-name-hint' : 'category-name-hint'
            }
          />
          {error && (
            <span id="category-name-error" role="alert" className="field-error">
              {error}
            </span>
          )}
          <span id="category-name-hint" className="field-hint">
            {t.hint}
          </span>
        </div>
        <p className="muted small">{t.existing(existing.map((c) => c.name).join(', '))}</p>
        <div className="actions">
          <button type="submit" className="button-primary" aria-disabled={busy ? true : undefined}>
            {t.submit}
          </button>
          <button type="button" className="button-secondary button-tall" onClick={dismiss}>
            {t.dismiss}
          </button>
        </div>
      </form>
    </dialog>
  )
}
