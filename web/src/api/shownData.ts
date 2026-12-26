import { ApiError } from './client'

/** A 403 or 404 is the server's answer: the data is no longer the user's to see. */
export const isRefusal = (error: unknown) =>
  error instanceof ApiError && (error.status === 403 || error.status === 404)

/**
 * What a page shows of a query that is read again while it is open (docs/conventions.md, Known
 * traps). A 5xx or a network fault keeps the data, and with it an open form or dialog. A refusal
 * takes it away; App.tsx also drops it from the cache, so a later fault does not bring it back (B-36).
 */
export function shownData<T>(query: { data: T | undefined; error: Error | null }): T | undefined {
  const { data, error } = query
  return isRefusal(error) ? undefined : data
}
