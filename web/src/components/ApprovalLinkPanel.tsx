import { useEffect, useRef, useState } from 'react'
import { ApiError } from '../api/client'
import { createApprovalLink, revokeApprovalLink } from '../api/quotes'
import type { CreatedApprovalLink, QuoteDetail } from '../api/types'
import { formatInstantInText, formatInstantDate } from '../lib/format'
import { strings } from '../strings.tr'
import { ApprovalLinkDialog } from './ApprovalLinkDialog'

const t = strings.approvalLink

/** Spec 0009, S-1 and S-2: the quote's customer link, for those who may read the quote. */
export function ApprovalLinkPanel({
  quote,
  canWrite,
  onChanged,
}: {
  quote: QuoteDetail
  canWrite: boolean
  onChanged: (quote: QuoteDetail) => void
}) {
  const createButton = useRef<HTMLButtonElement>(null)
  const message = useRef<HTMLParagraphElement>(null)
  // The key lives here while the dialog is open, not in the query cache (plan 0009, R-13).
  const [created, setCreated] = useState<CreatedApprovalLink | null>(null)
  const [revoked, setRevoked] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const link = quote.approvalLink
  const canCreate = canWrite && quote.status === 'Sent' && !quote.expired

  // The button that had the focus is gone with the link.
  const showRevoked = revoked && !link
  useEffect(() => {
    if (showRevoked) message.current?.focus()
  }, [showRevoked])

  // The buttons are not disabled while busy: that would drop the keyboard focus.
  const run = async (action: () => Promise<void>, failed: string) => {
    if (busy) return
    setBusy(true)
    setFailure(null)
    setRevoked(false)
    try {
      await action()
    } catch (error) {
      const status = error instanceof ApiError ? error.status : undefined
      const detail = error instanceof ApiError ? error.detail : undefined
      setFailure(status === 404 ? t.gone : status === 409 ? (detail ?? failed) : failed)
    }
    setBusy(false)
  }

  const create = () =>
    run(async () => {
      const result = await createApprovalLink(quote.id)
      setCreated(result)
      onChanged(result.quote)
    }, t.createFailed)

  const revoke = () =>
    run(async () => {
      onChanged(await revokeApprovalLink(quote.id))
      setRevoked(true)
    }, t.revokeFailed)

  if (!link && !canCreate && !revoked && !failure) return null
  const createButtonNode = canCreate && (
    <button
      ref={createButton}
      type="button"
      className="button-secondary button-tall"
      aria-disabled={busy ? true : undefined}
      onClick={() => void create()}
    >
      {link ? t.renew : t.create}
    </button>
  )

  return (
    <>
      {link && (
        <section className="link-box" aria-labelledby="link-box-title">
          <h3 id="link-box-title" className="link-box-title">
            {t.activeTitle}
          </h3>
          <p className="chain-sub">
            {t.activeMeta(
              formatInstantInText(link.expiresAt),
              link.createdByName,
              formatInstantDate(link.createdAt),
            )}
          </p>
          {canWrite && (
            <>
              <p className="field-hint link-box-note">
                {canCreate ? `${t.activeNote} ${t.activeNoteRenew}` : t.activeNote}
              </p>
              <div className="actions">
                {createButtonNode}
                <button
                  type="button"
                  className="button-secondary button-tall"
                  aria-disabled={busy ? true : undefined}
                  onClick={() => void revoke()}
                >
                  {t.revoke}
                </button>
              </div>
            </>
          )}
        </section>
      )}
      {showRevoked && (
        <p ref={message} role="status" tabIndex={-1} className="alert alert-info alert-flat">
          {t.revoked}
        </p>
      )}
      {!link && createButtonNode && <div className="actions">{createButtonNode}</div>}
      {failure && (
        <div role="alert" className="alert alert-error">
          {failure}
        </div>
      )}
      {created && (
        <ApprovalLinkDialog
          quote={created.quote}
          linkKey={created.key}
          expiresAt={created.expiresAt}
          onClose={() => {
            setCreated(null)
            createButton.current?.focus()
          }}
        />
      )}
    </>
  )
}
