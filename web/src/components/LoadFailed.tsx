import { ApiError, SessionExpiredError } from '../api/client'
import { isRefusal } from '../api/shownData'
import { strings } from '../strings.tr'

const t = strings.loadFailed

/** Every error the API writes carries a traceId; without one the server was not reached (spec 0011, S-1). */
const traceIdOf = (error: Error | null) => (error instanceof ApiError ? error.traceId : undefined)

/** `text` for a place without room for the whole panel; it still names an unreachable server (B-31). */
export const loadFailedText = (text: string, error: Error | null) =>
  traceIdOf(error) || error === null ? text : `${text} ${strings.unreachable.title}.`

/** For a quote that is not there: only the API's own answer means that it was not found. */
export const quoteFailedText = (error: Error | null) =>
  error === null || isRefusal(error)
    ? strings.quoteForm.notFound
    : loadFailedText(strings.quoteForm.loadFailed, error)

/** What a page shows instead of data it could not read; nothing when the session ended. */
export function LoadFailed({
  title,
  error,
  onRetry,
  retryLabel = t.retry,
}: {
  title: string
  error: Error | null
  onRetry: () => void
  /** For a part of a page that has another retry button. */
  retryLabel?: string
}) {
  if (error instanceof SessionExpiredError) return null
  const traceId = traceIdOf(error)
  return (
    <div role="alert" className="panel panel-center panel-error">
      <h2 className="panel-title-sm">{traceId ? title : strings.unreachable.title}</h2>
      <p className="panel-body">{traceId ? t.body : strings.unreachable.body}</p>
      {traceId && (
        <p className="panel-body">
          {t.supportCode} <code className="trace-id">{traceId}</code>
        </p>
      )}
      <button type="button" className="button-primary" onClick={onRetry}>
        {retryLabel}
      </button>
    </div>
  )
}
