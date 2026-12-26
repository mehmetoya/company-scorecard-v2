import { useRef, useState } from 'react'
import { ApiError } from '../api/client'
import { useModalDialog } from './useModalDialog'

/**
 * Asks before a change that cannot be undone. Focus starts on `dismissLabel`, the harmless answer.
 * `onConfirm` saves; when it fails the dialog stays and says why.
 */
export function ConfirmDialog({
  title,
  body,
  submitLabel,
  dismissLabel,
  failed,
  missing = failed,
  danger = false,
  onConfirm,
  onDone,
  onClose,
}: {
  title: string
  body: string
  submitLabel: string
  dismissLabel: string
  failed: string
  /** Said when the record is gone (404); trying again later would not help. */
  missing?: string
  /** The answer destroys something: its button is red. */
  danger?: boolean
  onConfirm: () => Promise<void>
  onDone: () => void
  onClose: () => void
}) {
  const dismissButton = useRef<HTMLButtonElement>(null)
  const { dialogProps, dismiss, leave } = useModalDialog(dismissButton, onClose)
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const confirm = async () => {
    if (busy) return
    setBusy(true)
    setFailure(null)
    try {
      await onConfirm()
      leave()
      onDone()
    } catch (error) {
      const status = error instanceof ApiError ? error.status : undefined
      if (status === 409) setFailure((error as ApiError).detail ?? failed)
      else setFailure(status === 404 ? missing : failed)
      setBusy(false)
    }
  }

  return (
    <dialog
      {...dialogProps}
      className="dialog"
      aria-labelledby="confirm-title"
      aria-describedby="confirm-body"
    >
      <div className="dialog-form">
        <h2 id="confirm-title" className="dialog-title">
          {title}
        </h2>
        <p id="confirm-body" className="muted small">
          {body}
        </p>
        {failure && (
          <div role="alert" className="alert alert-error">
            {failure}
          </div>
        )}
        <div className="actions">
          <button
            type="button"
            className={danger ? 'button-primary button-danger' : 'button-primary'}
            aria-disabled={busy ? true : undefined}
            onClick={() => void confirm()}
          >
            {submitLabel}
          </button>
          <button
            ref={dismissButton}
            type="button"
            className="button-secondary button-tall"
            onClick={dismiss}
          >
            {dismissLabel}
          </button>
        </div>
      </div>
    </dialog>
  )
}
