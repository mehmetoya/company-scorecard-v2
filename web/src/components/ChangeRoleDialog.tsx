import { useRef, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import type { Role, UserAccount } from '../api/types'
import { changeUserRole } from '../api/users'
import { strings } from '../strings.tr'
import { useModalDialog } from './useModalDialog'

const t = strings.users
const roles = Object.keys(strings.roles) as Role[]

/**
 * S-7 (spec 0010, R-4). The server keeps the last active Owner; its reason is shown here. The user is
 * pinned as opened: the list may refetch meanwhile, and saving an untouched role must not write the
 * old one over another Owner's change.
 */
export function ChangeRoleDialog({
  user: current,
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
  const [user] = useState(current)
  const select = useRef<HTMLSelectElement>(null)
  const { dialogProps, dismiss, leave } = useModalDialog(select, onClose)
  const [role, setRole] = useState<Role>(user.role)
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    if (role === user.role) return dismiss()
    setBusy(true)
    setFailure(null)
    try {
      const changed = await changeUserRole(user.id, role)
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
      aria-labelledby="role-title"
      aria-describedby={linkCount > 0 ? 'role-body role-links' : 'role-body'}
    >
      <form noValidate onSubmit={(e) => void submit(e)} className="dialog-form">
        <h2 id="role-title" className="dialog-title">
          {t.roleDialog.title}
        </h2>
        <p id="role-body" className="muted small">
          {t.roleDialog.body(user.displayName, strings.roles[user.role])}
        </p>
        {linkCount > 0 && (
          <p id="role-links" className="small">
            {t.approvalLinks.dialogNote(linkCount)}
          </p>
        )}
        {failure && (
          <div role="alert" id="role-failure" className="alert alert-error">
            {failure}
          </div>
        )}
        <div className="field">
          <label htmlFor="new-role">{t.roleDialog.newRole}</label>
          <select
            id="new-role"
            ref={select}
            value={role}
            onChange={(e) => setRole(e.target.value as Role)}
            aria-invalid={failure ? true : undefined}
            aria-describedby={failure ? 'role-failure' : 'new-role-hint'}
          >
            {roles.map((r) => (
              <option key={r} value={r}>
                {strings.roles[r]}
              </option>
            ))}
          </select>
          <span id="new-role-hint" className="small muted">
            {t.form.roleHints[role]}
          </span>
        </div>
        <div className="actions">
          <button type="submit" className="button-primary" aria-disabled={busy ? true : undefined}>
            {t.roleDialog.submit}
          </button>
          <button type="button" className="button-secondary button-tall" onClick={dismiss}>
            {t.cancel}
          </button>
        </div>
      </form>
    </dialog>
  )
}
