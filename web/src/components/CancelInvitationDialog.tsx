import { useRef, useState } from 'react'
import { ApiError } from '../api/client'
import type { UserAccount } from '../api/types'
import { cancelInvitation } from '../api/users'
import { strings } from '../strings.tr'
import { useModalDialog } from './useModalDialog'

const t = strings.users

/** B-33. As in CloseUserDialog, focus starts on Vazgeç: Enter alone never deletes anyone. */
export function CancelInvitationDialog({
  user,
  onClose,
  onCancelled,
}: {
  user: UserAccount
  onClose: () => void
  onCancelled: (user: UserAccount) => void
}) {
  const cancel = useRef<HTMLButtonElement>(null)
  const { dialogProps, dismiss, leave } = useModalDialog(cancel, onClose)
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const confirm = async () => {
    if (busy) return
    setBusy(true)
    setFailure(null)
    try {
      await cancelInvitation(user.id)
      leave()
      onCancelled(user)
    } catch (error) {
      setFailure((error instanceof ApiError && error.detail) || t.failed)
      setBusy(false)
    }
  }

  return (
    <dialog
      {...dialogProps}
      className="dialog"
      aria-labelledby="cancel-invitation-title"
      aria-describedby="cancel-invitation-body"
    >
      <div className="dialog-form">
        <h2 id="cancel-invitation-title" className="dialog-title">
          {t.cancelDialog.title(user.displayName)}
        </h2>
        <p id="cancel-invitation-body" className="muted small">
          {t.cancelDialog.body(user.email)}
        </p>
        {failure && (
          <div role="alert" className="alert alert-error">
            {failure}
          </div>
        )}
        <div className="actions">
          <button
            type="button"
            className="button-primary button-danger"
            aria-disabled={busy ? true : undefined}
            onClick={() => void confirm()}
          >
            {t.cancelDialog.submit}
          </button>
          <button
            ref={cancel}
            type="button"
            className="button-secondary button-tall"
            onClick={dismiss}
          >
            {t.cancel}
          </button>
        </div>
      </div>
    </dialog>
  )
}
