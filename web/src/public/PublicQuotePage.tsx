import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState, type ReactNode } from 'react'
import { ApiError, RateLimitedError } from '../api/client'
import { Brand } from '../components/Brand'
import { formatDate, formatInstantInText, formatMoney, waitLong, waitShort } from '../lib/format'
import { strings } from '../strings.tr'
import { ApproveStep } from './ApproveStep'
import { approvePublicQuote, openPublicQuote, type PublicQuote } from './publicApi'

const t = strings.publicQuote

function Frame({
  organization,
  centered = false,
  children,
}: {
  organization?: string
  centered?: boolean
  children: ReactNode
}) {
  return (
    <div className="public">
      <header className="public-header">{organization ?? <Brand />}</header>
      <main className={centered ? 'public-main public-main-center' : 'public-main'}>
        {children}
      </main>
      {organization && <footer className="public-footer">{t.footer}</footer>}
    </div>
  )
}

/** The screen's heading; after a click it takes the focus, so the new screen is read out. */
function Title({ focus, children }: { focus: boolean; children: ReactNode }) {
  const heading = useRef<HTMLHeadingElement>(null)
  useEffect(() => {
    if (focus) heading.current?.focus()
  }, [focus])
  return (
    <h1 ref={heading} tabIndex={-1} className="public-title">
      {children}
    </h1>
  )
}

/** S-6 and a page that could not be loaded. */
function Message({
  title,
  body,
  focus,
  children,
}: {
  title: string
  body: string
  focus: boolean
  children?: ReactNode
}) {
  return (
    <Frame centered>
      <section className="public-card">
        <Title focus={focus}>{title}</Title>
        <p className="public-text">{body}</p>
        {children}
      </section>
    </Frame>
  )
}

/** S-8: the wait counts down on the button; the text keeps what the server said. */
function TooManyRequests({ seconds, onRetry }: { seconds: number; onRetry: () => void }) {
  const [left, setLeft] = useState(seconds)
  const waiting = left > 0
  useEffect(() => {
    const until = Date.now() + seconds * 1000
    const timer = setInterval(() => {
      const remaining = Math.max(0, Math.ceil((until - Date.now()) / 1000))
      setLeft(remaining)
      if (remaining === 0) clearInterval(timer)
    }, 1000)
    return () => {
      clearInterval(timer)
    }
  }, [seconds])
  return (
    <Message title={t.limitTitle} body={t.limitBody(waitLong(seconds))} focus>
      <button
        type="button"
        className="button-primary button-block"
        aria-disabled={waiting}
        onClick={() => {
          if (!waiting) onRetry()
        }}
      >
        {t.retry}
        {waiting && <span>{t.waitSuffix(waitShort(left))}</span>}
      </button>
      <p role="status" className="visually-hidden">
        {waiting ? '' : t.canRetry}
      </p>
    </Message>
  )
}

/** S-3 and S-7: the quote; a closed approval says why, next to a button that does nothing. */
function QuoteScreen({
  quote,
  changed,
  focus,
  onApprove,
}: {
  quote: PublicQuote
  changed: boolean
  focus: boolean
  onApprove: () => void
}) {
  const reason =
    quote.state === 'Updating'
      ? t.updating
      : quote.state === 'Expired'
        ? { title: t.expiredTitle, body: t.expiredBody(formatDate(quote.validUntil)) }
        : quote.state === 'Closed'
          ? t.closed
          : null
  // An approval that was just refused: the reason is the news, so it takes the focus.
  const refused = changed && reason !== null
  const reasonBox = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (refused) reasonBox.current?.focus()
  }, [refused])
  return (
    <Frame organization={quote.organization}>
      {reason && (
        <div
          ref={reasonBox}
          id="closed-reason"
          role={refused ? 'alert' : undefined}
          tabIndex={-1}
          className="alert alert-warning public-reason"
        >
          {refused && (
            <>
              {t.notTaken} <br />
            </>
          )}
          <strong>{reason.title}</strong> <br />
          {reason.body}
        </div>
      )}
      {changed && !reason && (
        <div role="alert" className="alert alert-warning">
          {t.changed}
        </div>
      )}
      <section className="public-card">
        <p className="public-sub">{t.numberAndRevision(quote.number, quote.revision)}</p>
        <Title focus={focus && !refused}>{quote.title}</Title>
        <div>
          <div className="public-amount">{formatMoney(quote.amount)}</div>
          <div className="public-sub">{t.vatNote}</div>
        </div>
        {quote.scopeNote && (
          <div className="public-scope">
            <h2 className="public-label">{t.scope}</h2>
            <p className="public-note">{quote.scopeNote}</p>
          </div>
        )}
        <dl className="kv">
          <div className="public-row">
            <dt>{t.validUntil}</dt>
            <dd>{formatDate(quote.validUntil)}</dd>
          </div>
        </dl>
      </section>
      <button
        type="button"
        className="button-primary button-block"
        aria-disabled={reason !== null}
        aria-describedby={reason ? 'closed-reason' : undefined}
        onClick={() => {
          if (!reason) onApprove()
        }}
      >
        {t.approve}
      </button>
      <p className="public-sub">{t.questions}</p>
    </Frame>
  )
}

/** S-5: the record, for whoever opens the link until it expires. */
function ApprovedScreen({
  quote,
  approval,
  focus,
}: {
  quote: PublicQuote
  approval: NonNullable<PublicQuote['approval']>
  focus: boolean
}) {
  const at = formatInstantInText(approval.approvedAt)
  return (
    <Frame organization={quote.organization}>
      <section className="public-card">
        <div>
          <span className="status status-won">{t.approvedBadge}</span>
        </div>
        <Title focus={focus}>{t.approvedTitle}</Title>
        <p className="public-text">{t.approvedBody(approval.name, at)}</p>
      </section>
      <section className="public-card">
        <p className="public-sub">{t.numberAndRevision(quote.number, quote.revision)}</p>
        <h2 className="public-quote-title">{quote.title}</h2>
        <dl className="kv">
          <div className="public-row">
            <dt>{t.approvedAmount}</dt>
            <dd>{formatMoney(quote.amount)}</dd>
          </div>
          <div className="public-row">
            <dt>{t.approver}</dt>
            <dd>{approval.name}</dd>
          </div>
          <div className="public-row">
            <dt>{t.approvedAt}</dt>
            <dd>{at}</dd>
          </div>
        </dl>
        {quote.scopeNote && <p className="public-note">{quote.scopeNote}</p>}
      </section>
      <p className="public-sub">{t.recordUntil(formatInstantInText(quote.linkExpiresAt))}</p>
    </Frame>
  )
}

/** Spec 0009, S-3…S-8. `visit` names the cached answer; the key itself is kept out of the cache. */
export function PublicQuotePage({ linkKey, visit }: { linkKey: string; visit: number }) {
  const queryClient = useQueryClient()
  const queryKey = ['public-quote', visit]
  const query = useQuery({
    queryKey,
    queryFn: () => openPublicQuote(linkKey),
    enabled: linkKey !== '',
  })
  // The quote as it was when the customer pressed "Teklifi onayla". The approval step shows this copy
  // and sends its revision, so nothing read later can swap what is being approved (R-3).
  const [approving, setApproving] = useState<PublicQuote | null>(null)
  const [name, setName] = useState('')
  const [changed, setChanged] = useState(false)
  // A 429 on the approval; the typed name is kept for the next try.
  const [limited, setLimited] = useState<number | null>(null)
  // The first screen does not grab the focus; every screen after a click does.
  const [acted, setActed] = useState(false)

  const number = query.data?.number
  useEffect(() => {
    document.title = number ? t.pageTitle(number) : strings.appName
  }, [number])

  if (linkKey === '' || (query.error instanceof ApiError && query.error.status === 404))
    return <Message title={t.invalidTitle} body={t.invalidBody} focus={acted} />

  if (limited !== null)
    return (
      <TooManyRequests
        seconds={limited}
        onRetry={() => {
          setLimited(null)
        }}
      />
    )

  if (query.isError) {
    const retry = () => {
      setActed(true)
      void query.refetch()
    }
    return query.error instanceof RateLimitedError ? (
      <TooManyRequests
        key={query.errorUpdatedAt}
        seconds={query.error.retryAfterSeconds}
        onRetry={retry}
      />
    ) : (
      <Message title={t.failedTitle} body={t.failedBody} focus={acted}>
        <button type="button" className="button-primary button-block" onClick={retry}>
          {t.retry}
        </button>
      </Message>
    )
  }

  if (query.isPending)
    return (
      <Frame centered>
        <p role="status" className="public-text">
          {t.loading}
        </p>
      </Frame>
    )

  const quote = query.data

  const approve = async (shown: PublicQuote) => {
    try {
      const approved = await approvePublicQuote(linkKey, shown.revision, name.trim())
      queryClient.setQueryData(queryKey, approved)
      setApproving(null)
    } catch (error) {
      if (error instanceof RateLimitedError) {
        setLimited(error.retryAfterSeconds)
      } else if (error instanceof ApiError && (error.status === 409 || error.status === 404)) {
        // The quote or the link is not what was on the screen: show what it is now (R-3).
        await query.refetch()
        setChanged(true)
        setApproving(null)
      } else {
        throw error
      }
    }
  }

  if (quote.approval)
    return <ApprovedScreen quote={quote} approval={quote.approval} focus={acted} />
  if (approving)
    return (
      <Frame organization={approving.organization}>
        <Title focus>{t.approveTitle}</Title>
        <ApproveStep
          quote={approving}
          name={name}
          onName={setName}
          onApprove={() => approve(approving)}
          onBack={() => {
            setApproving(null)
          }}
        />
      </Frame>
    )
  return (
    <QuoteScreen
      quote={quote}
      changed={changed}
      focus={acted}
      onApprove={() => {
        setActed(true)
        setChanged(false)
        setApproving(quote)
      }}
    />
  )
}
