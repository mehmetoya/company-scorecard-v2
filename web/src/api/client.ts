// The only place that talks to the API. The access token lives in memory only (docs/security.md);
// the refresh token is an HttpOnly cookie the browser sends to /api/auth on its own.

export class ApiError extends Error {
  readonly status: number
  readonly code: string | undefined
  readonly traceId: string | undefined
  readonly detail: string | undefined
  /** A 400's field errors: field name → messages. */
  readonly fields: Record<string, string[]>

  constructor(
    status: number,
    code?: string,
    traceId?: string,
    detail?: string,
    fields: Record<string, string[]> = {},
  ) {
    super(`API ${status}${code ? ` ${code}` : ''}`)
    this.name = 'ApiError'
    this.status = status
    this.code = code
    this.traceId = traceId
    this.detail = detail
    this.fields = fields
  }
}

/** Too many sign-in attempts from this address (spec 0002, S-2): wait, then try again. */
export class RateLimitedError extends Error {
  readonly retryAfterSeconds: number

  constructor(retryAfterSeconds: number) {
    super('rate limited')
    this.name = 'RateLimitedError'
    this.retryAfterSeconds = retryAfterSeconds
  }
}

/** Thrown when the session cannot be renewed: the user must sign in again (S-3). */
export class SessionExpiredError extends Error {
  constructor() {
    super('session expired')
    this.name = 'SessionExpiredError'
  }
}

/**
 * The session in this browser became another person's (a sign-in in a second tab, B-43). The request
 * was the first person's, so it is not sent again in the second one's name.
 */
export class OtherUserError extends Error {
  constructor() {
    super('the session belongs to another user')
    this.name = 'OtherUserError'
  }
}

let accessToken: string | null = null
/** Whose access token it is, and in which role; stays readable for the comparison after a renewal. */
let holder: string | null = null
let refreshing: Promise<boolean> | null = null
let onSessionExpired: () => void = () => {}
let onOtherUser: () => void = () => {}

export function setSessionExpiredHandler(handler: () => void): void {
  onSessionExpired = handler
}

/** Called when a renewal hands this tab the token of another person, or of the same one in another role. */
export function setOtherUserHandler(handler: () => void): void {
  onOtherUser = handler
}

/** Who the server's token (JWT) speaks for: the user and the role; null when it cannot be read. */
function identityOf(token: string): string | null {
  try {
    const claims = (token.split('.')[1] ?? '').replace(/-/g, '+').replace(/_/g, '/')
    const { sub, role } = JSON.parse(atob(claims)) as { sub?: unknown; role?: unknown }
    return typeof sub === 'string' ? `${sub} ${String(role)}` : null
  } catch {
    return null
  }
}

function hold(token: string): void {
  accessToken = token
  holder = identityOf(token)
}

export function clearSession(): void {
  accessToken = null
  holder = null
}

export function hasAccessToken(): boolean {
  return accessToken !== null
}

const url = (path: string) => new URL(path, window.location.origin)

async function toApiError(response: Response): Promise<ApiError> {
  try {
    const body = (await response.json()) as {
      code?: string
      traceId?: string
      detail?: string
      errors?: Record<string, string[]>
    }
    return new ApiError(response.status, body.code, body.traceId, body.detail, body.errors ?? {})
  } catch {
    return new ApiError(response.status)
  }
}

/** One refresh at a time: concurrent 401s wait for the same renewal. */
export function refreshSession(): Promise<boolean> {
  refreshing ??= (async () => {
    // Another tab signed out on this device (review round 1, M-1): no renewal, retry the sign-out.
    if (signedOutOnThisDevice()) {
      clearSession()
      void postLogout()
      return false
    }
    try {
      const response = await fetch(url('/api/auth/refresh'), {
        method: 'POST',
        credentials: 'same-origin',
      })
      if (!response.ok) {
        clearSession()
        return false
      }
      const before = holder
      hold(((await response.json()) as { accessToken: string }).accessToken)
      if (before !== null && holder !== before) onOtherUser()
      return true
    } catch {
      clearSession()
      return false
    }
  })().finally(() => {
    refreshing = null
  })
  return refreshing
}

function send(path: string, init: RequestInit = {}): Promise<Response> {
  const headers = new Headers(init.headers)
  if (accessToken) headers.set('Authorization', `Bearer ${accessToken}`)
  return fetch(url(path), { ...init, headers, credentials: 'same-origin' })
}

/**
 * A 401 refreshes once and retries; a failed refresh ends the session. The retry and the answer are
 * only for the person who asked: whose session it is may have changed at this renewal, at an earlier
 * one, or by a sign-out while the answer was on its way. A page that is gone would still write such
 * an answer into the cache the next person reads (B-43).
 */
async function sendRenewing<T>(
  path: string,
  init?: () => RequestInit,
  read: (response: Response) => Promise<T> = (response) => response.json() as Promise<T>,
): Promise<T> {
  const asker = holder
  const stillTheirs = () => {
    if (asker !== null && holder !== asker) throw new OtherUserError()
  }
  let response = await send(path, init?.())
  if (response.status === 401) {
    if (!(await refreshSession())) {
      onSessionExpired()
      throw new SessionExpiredError()
    }
    stillTheirs()
    response = await send(path, init?.())
  }
  const error = response.ok ? null : await toApiError(response)
  const body = error ? null : await read(response)
  stillTheirs()
  if (error) throw error
  return body as T
}

/** GET with silent renewal. */
export const apiGet = <T>(path: string): Promise<T> => sendRenewing<T>(path)

/** POST/PUT with the same silent renewal as GET; the error keeps the server's field errors (400). */
export const apiSend = <T>(method: 'POST' | 'PUT', path: string, body: unknown): Promise<T> =>
  sendRenewing<T>(path, () => ({
    method,
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  }))

/** A file as the whole body of a POST (spec 0012); the answer is JSON. */
export const apiSendFile = <T>(path: string, file: ArrayBuffer, type: string): Promise<T> =>
  sendRenewing<T>(path, () => ({ method: 'POST', headers: { 'Content-Type': type }, body: file }))

/** GET of a file; a link cannot do it, because the access token lives in memory only. */
export const apiDownload = (path: string): Promise<Blob> =>
  sendRenewing(path, undefined, (response) => response.blob())

/** A POST without a session (sign-in, one-time links); they share the server's per-address limit. */
export async function postAnonymous(path: string, body: unknown): Promise<Response> {
  const response = await fetch(url(path), {
    method: 'POST',
    credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })
  if (response.status === 429) {
    const seconds = Number(response.headers.get('Retry-After'))
    throw new RateLimitedError(Number.isFinite(seconds) && seconds > 0 ? Math.ceil(seconds) : 60)
  }
  if (!response.ok) throw await toApiError(response)
  return response
}

export async function login(email: string, password: string): Promise<void> {
  const response = await postAnonymous('/api/auth/login', { email, password })
  hold(((await response.json()) as { accessToken: string }).accessToken)
  markSignedOut(false)
}

// Spec 0002, R-7: "signed out on this device" survives a reload, so a sign-out the server never
// heard of does not come back through the refresh cookie. Only this flag is stored, nothing secret.
export const SIGNED_OUT = 'sk_signed_out'

// Storage can be blocked (site data off). This tab then remembers its own last sign-in or sign-out
// (spec 0011, R-4), so a session here outlives the access token; a new page load knows neither and
// counts as signed out, the safe side (review round 1, L-3).
let signedOutInThisTab: boolean | null = null

export function signedOutOnThisDevice(): boolean {
  try {
    return localStorage.getItem(SIGNED_OUT) !== null
  } catch {
    return signedOutInThisTab ?? true
  }
}

function markSignedOut(on: boolean): void {
  try {
    if (on) localStorage.setItem(SIGNED_OUT, '1')
    else localStorage.removeItem(SIGNED_OUT)
  } catch {
    signedOutInThisTab = on
  }
}

async function postLogout(): Promise<boolean> {
  try {
    const response = await fetch(url('/api/auth/logout'), {
      method: 'POST',
      credentials: 'same-origin',
    })
    if (!response.ok) return false
    markSignedOut(false)
    return true
  } catch {
    return false
  }
}

/** Ends the session on this device whatever happens; true when the server ended it too. */
export function logout(): Promise<boolean> {
  clearSession()
  markSignedOut(true)
  return postLogout()
}

/** A sign-out the server did not hear yet: try once more (page load). */
export function retryPendingLogout(): Promise<boolean> {
  return signedOutOnThisDevice() ? postLogout() : Promise.resolve(true)
}
