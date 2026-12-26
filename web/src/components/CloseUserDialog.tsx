import { useRef, useState } from 'react'
import { ApiError } from '../api/client'
import type { UserAccount } from '../api/types'
import { closeUser } from '../api/users'
import { strings } from '../strings.tr'
import { useModalDialog } from './useModalDialog'

const t = strings.users

/** S-6 (spec 0010, R-4). Focus starts on Vazgeç: Enter alone never closes an account. */
export function CloseUserDialog({
  user,
  linkCount,
  onClose,
  onChanged,
}: {
  user: UserAccount
  /** Customer links the user made that work on (B-45). */
  linkCount: number
  onClose: () => void
  onChanged: (changed: UserAccount) => void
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
      const changed = await closeUser(user.id)
      leave()
      onChanged(changed)
    } catch (error) {
      setFailure((error instanceof ApiError && error.detail) || t.failed)
      setBusy(false)
    }
  }

  return (
    <dialog
      {...dialogProps}
      className="dialog"
      aria-labelledby="close-user-title"
      aria-describedby={linkCount > 0 ? 'close-user-body close-user-links' : 'close-user-body'}
    >
      <div className="dialog-form">
        <h2 id="close-user-title" className="dialog-title">
          {t.closeDialog.title(user.displayName)}
        </h2>
        <p id="close-user-body" className="muted small">
          {t.closeDialog.body}
        </p>
        <p className="muted small">{t.closeDialog.kept}</p>
        {linkCount > 0 && (
          <p id="close-user-links" className="small">
            {t.approvalLinks.dialogNote(linkCount)}
          </p>
        )}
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
            {t.closeDialog.submit}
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
