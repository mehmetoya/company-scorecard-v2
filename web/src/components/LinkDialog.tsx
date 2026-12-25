import { useRef, useState } from 'react'
import type { UserLink } from '../api/types'
import { formatInstantDate, formatInstantDateTime } from '../lib/format'
import { strings } from '../strings.tr'
import { useModalDialog } from './useModalDialog'

const t = strings.users.link

/**
 * S-3 (spec 0010, R-2, R-5): the link is shown once, here; closing the dialog forgets it. The key
 * sits in the address's fragment, so opening the link never sends it to a server or a log.
 */
export function LinkDialog({ link, onClose }: { link: UserLink; onClose: () => void }) {
  const copyButton = useRef<HTMLButtonElement>(null)
  const address = useRef<HTMLInputElement>(null)
  const { dialogProps, dismiss } = useModalDialog(copyButton, onClose)
  const [copied, setCopied] = useState<boolean | null>(null)
  const invitation = link.user.status === 'Invited'
  const url = `${window.location.origin}${invitation ? '/davet' : '/parola-sifirla'}#${link.key}`

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(url)
      setCopied(true)
    } catch {
      address.current?.select()
      setCopied(false)
    }
  }

  return (
    <dialog
      {...dialogProps}
      className="dialog dialog-wide"
      aria-labelledby="link-title"
      aria-describedby="link-once"
    >
      <div className="dialog-form">
        <h2 id="link-title" className="dialog-title">
          {invitation ? t.invitationTitle : t.resetTitle}
        </h2>
        <p className="muted small">
          {link.user.displayName} · {link.user.email} · {strings.roles[link.user.role]}
        </p>
        <div id="link-once" className="alert alert-warning">
          {t.once}
        </div>
        <div className="field">
          <label htmlFor="link-address">{invitation ? t.invitationLabel : t.resetLabel}</label>
          <div className="copy-row">
            <input id="link-address" ref={address} readOnly value={url} />
            <button
              ref={copyButton}
              type="button"
              className="button-primary"
              onClick={() => void copy()}
            >
              {t.copy}
            </button>
          </div>
          <span role="status" className="small">
            {copied === null ? '' : copied ? t.copied : t.copyFailed}
          </span>
        </div>
        <p className="small muted">
          {invitation
            ? t.invitationNote(formatInstantDate(link.expiresAt))
            : t.resetNote(formatInstantDateTime(link.expiresAt))}
        </p>
        <div className="actions">
          <button type="button" className="button-secondary button-tall" onClick={dismiss}>
            {t.done}
          </button>
        </div>
      </div>
    </dialog>
  )
}
