import { useRef } from 'react'
import { OtherUserError, SessionExpiredError } from '../api/client'
import { isRefusal } from '../api/shownData'
import { strings } from '../strings.tr'

const t = strings.stale

/**
 * B-35: a failed re-read keeps the data the page had (api/shownData.ts), so the page says that it may
 * be old. The region is there from the start, or a screen reader would not announce its first text.
 */
export function StaleNotice({
  query,
  what,
}: {
  query: { data: unknown; error: Error | null; refetch: () => unknown }
  what: 'list' | 'record'
}) {
  const region = useRef<HTMLDivElement>(null)
  const { data, error } = query
  const stale =
    data !== undefined &&
    error !== null &&
    !isRefusal(error) &&
    !(error instanceof SessionExpiredError || error instanceof OtherUserError)

  return (
    <div ref={region} tabIndex={-1} aria-live="polite" className="stale-region">
      {stale && (
        <div className="alert alert-warning stale-notice">
          <p>{t[what]}</p>
          <button
            type="button"
            className="button-secondary button-tall"
            onClick={() => {
              // The button goes when the read succeeds; the focus stays at its place.
              region.current?.focus()
              void query.refetch()
            }}
          >
            {t.retry}
          </button>
        </div>
      )}
    </div>
  )
}
