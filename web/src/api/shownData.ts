import { ApiError } from './client'

/**
 * What a page shows of a query that is read again while it is open (docs/conventions.md, Known
 * traps). A 5xx or a network fault keeps the data, and with it an open form or dialog. A 403 or 404
 * is the server's answer: the data is no longer the user's to see, so there is none to show.
 */
export function shownData<T>(query: { data: T | undefined; error: Error | null }): T | undefined {
  const { data, error } = query
  const refused = error instanceof ApiError && (error.status === 403 || error.status === 404)
  return refused ? undefined : data
}
