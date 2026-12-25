import { useQueryClient, type UseQueryResult } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { quoteKeys, revokeApprovalLink } from '../api/quotes'
import { shownData } from '../api/shownData'
import type { UserApprovalLink } from '../api/types'
import { userKeys } from '../api/users'
import { formatInstantDate } from '../lib/format'
import { strings } from '../strings.tr'

const t = strings.users.approvalLinks

/**
 * B-45: the customer links a user made and therefore knows. They work on when the user is closed or
 * gets another role, because the customer holds the same link; the Owner ends the ones that must stop.
 */
export function UserApprovalLinks({
  userId,
  query,
}: {
  userId: string
  query: UseQueryResult<UserApprovalLink[]>
}) {
  const queryClient = useQueryClient()
  const message = useRef<HTMLParagraphElement>(null)
  const [revoked, setRevoked] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const links = shownData(query) ?? []

  // The button that had the focus is gone with its link.
  useEffect(() => {
    if (revoked) message.current?.focus()
  }, [revoked])

  // As in ApprovalLinkPanel: not disabled while busy, that would drop the keyboard focus.
  const revoke = async (link: UserApprovalLink) => {
    if (busy) return
    setBusy(true)
    setFailure(null)
    setRevoked(null)
    try {
      await revokeApprovalLink(link.quoteId, link.linkId)
      queryClient.setQueryData<UserApprovalLink[]>(userKeys.approvalLinks(userId), (all) =>
        all?.filter((l) => l.quoteId !== link.quoteId),
      )
      setRevoked(link.number)
      void queryClient.invalidateQueries({ queryKey: quoteKeys.all })
    } catch {
      setFailure(t.revokeFailed)
    }
    void queryClient.invalidateQueries({ queryKey: userKeys.approvalLinks(userId) })
    setBusy(false)
  }

  if (query.isError && !query.data)
    return (
      <div role="alert" className="alert alert-error">
        <p className="alert-text">{t.loadFailed}</p>
        <button
          type="button"
          className="button-secondary button-tall"
          onClick={() => void query.refetch()}
        >
          {strings.users.retry}
        </button>
      </div>
    )
  if (links.length === 0 && !revoked && !failure) return null

  return (
    <div className="link-box">
      {links.length > 0 && (
        <>
          <h3 id="user-links-title" className="link-box-title">
            {t.title}
          </h3>
          <p className="field-hint link-box-note">{t.note}</p>
          <ul className="user-links" aria-labelledby="user-links-title">
            {links.map((link) => (
              <li key={link.quoteId}>
                <span>
                  {link.number} · {link.title}
                </span>
                <span className="small muted">
                  {t.meta(link.customerTitle, formatInstantDate(link.expiresAt))}
                </span>
                <button
                  type="button"
                  className="button-secondary button-tall"
                  aria-label={t.revokeLabel(link.number)}
                  aria-disabled={busy ? true : undefined}
                  onClick={() => void revoke(link)}
                >
                  {t.revoke}
                </button>
              </li>
            ))}
          </ul>
        </>
      )}
      {revoked && (
        <p ref={message} role="status" tabIndex={-1} className="alert alert-info alert-flat">
          {t.revoked(revoked)}
        </p>
      )}
      {failure && (
        <div role="alert" className="alert alert-error">
          {failure}
        </div>
      )}
    </div>
  )
}
