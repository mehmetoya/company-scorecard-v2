// Spec 0009: the customer page's own calls. No session, no cookie, no internal endpoint.
import { ApiError, RateLimitedError } from '../api/client'
import type { Money } from '../api/types'

export const PUBLIC_QUOTE_PATH = '/onay'

/** The key sits in the fragment, which a browser never sends anywhere (docs/security.md). */
export const publicQuoteLink = (key: string) =>
  `${window.location.origin}${PUBLIC_QUOTE_PATH}#${key}`

export type PublicQuoteState = 'Open' | 'Updating' | 'Expired' | 'Closed' | 'Approved'

export interface PublicQuote {
  state: PublicQuoteState
  organization: string
  number: string
  title: string
  revision: number
  amount: Money
  scopeNote: string | null
  validUntil: string
  linkExpiresAt: string
  approval: { name: string; approvedAt: string } | null
}

/** The key travels in the Authorization header only: never in a URL or a body. */
async function call(path: string, key: string, init: RequestInit = {}): Promise<PublicQuote> {
  const headers = new Headers(init.headers)
  headers.set('Authorization', `QuoteKey ${key}`)
  const response = await fetch(new URL(path, window.location.origin), {
    ...init,
    headers,
    credentials: 'omit',
    cache: 'no-store',
  })
  if (response.ok) return (await response.json()) as PublicQuote
  if (response.status === 429) {
    const seconds = Number(response.headers.get('Retry-After'))
    throw new RateLimitedError(Number.isFinite(seconds) && seconds > 0 ? Math.ceil(seconds) : 60)
  }
  const problem = (await response.json().catch(() => ({}))) as {
    code?: string
    traceId?: string
    detail?: string
    errors?: Record<string, string[]>
  }
  throw new ApiError(
    response.status,
    problem.code,
    problem.traceId,
    problem.detail,
    problem.errors ?? {},
  )
}

export const openPublicQuote = (key: string) => call('/public/quote', key)

export const approvePublicQuote = (key: string, revision: number, name: string) =>
  call('/public/quote/approval', key, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ revision, name }),
  })
