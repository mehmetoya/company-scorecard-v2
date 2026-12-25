import { useRef, useState } from 'react'
import type { QuoteDetail } from '../api/types'
import { formatInstantInText, formatMoney } from '../lib/format'
import { publicQuoteLink } from '../public/publicApi'
import { strings } from '../strings.tr'
import { useModalDialog } from './useModalDialog'

const t = strings.approvalLink

/** Spec 0009, S-1: the one time the link is shown. Closing the dialog forgets the key. */
export function ApprovalLinkDialog({
  quote,
  linkKey,
  expiresAt,
  onClose,
}: {
  quote: QuoteDetail
  linkKey: string
  expiresAt: string
  onClose: () => void
}) {
  const copyButton = useRef<HTMLButtonElement>(null)
  const input = useRef<HTMLInputElement>(null)
  const { dialogProps, dismiss } = useModalDialog(copyButton, onClose)
  const [message, setMessage] = useState('')
  const current = quote.revisions.at(-1)
  const link = publicQuoteLink(linkKey)

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(link)
      setMessage(t.copied)
    } catch {
      // No permission, or a page without https: the user copies it by hand.
      input.current?.select()
      setMessage(t.copyFailed)
    }
  }

  return (
    <dialog {...dialogProps} className="dialog dialog-wide" aria-labelledby="link-title">
      <div className="dialog-form">
        <h2 id="link-title" className="dialog-title">
          {t.readyTitle}
        </h2>
        <p className="muted small">
          {t.readyMeta(
            quote.number,
            quote.title,
            current?.number ?? 0,
            formatMoney(current?.amount ?? ''),
          )}
        </p>
        <div className="alert alert-warning">{t.onlyNow}</div>
        <div className="field">
          <label htmlFor="customer-link">{t.linkLabel}</label>
          <div className="link-row">
            <input ref={input} id="customer-link" className="link-input" readOnly value={link} />
            <button
              ref={copyButton}
              type="button"
              className="button-primary"
              onClick={() => void copy()}
            >
              {t.copy}
            </button>
          </div>
          <span role="status" className="field-hint">
            {message}
          </span>
        </div>
        <p className="muted small">{t.readyNote(formatInstantInText(expiresAt))}</p>
        <div className="actions">
          <button type="button" className="button-secondary button-tall" onClick={dismiss}>
            {t.dismiss}
          </button>
        </div>
      </div>
    </dialog>
  )
}
