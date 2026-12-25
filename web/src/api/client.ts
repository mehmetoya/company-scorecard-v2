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
/** Whose access token it is; stays readable for the comparison after a renewal. */
let holder: string | null = null
let refreshing: Promise<boolean> | null = null
let onSessionExpired: () => void = () => {}
let onOtherUser: () => void = () => {}

export function setSessionExpiredHandler(handler: () => void): void {
  onSessionExpired = handler
}

/** Called when a renewal hands this tab another person's access token. */
export function setOtherUserHandler(handler: () => void): void {
  onOtherUser = handler
}

/** The user id in the server's token (JWT, "sub"); null when it cannot be read. */
function subjectOf(token: string): string | null {
  try {
    const claims = (token.split('.')[1] ?? '').replace(/-/g, '+').replace(/_/g, '/')
    const { sub } = JSON.parse(atob(claims)) as { sub?: unknown }
    return typeof sub === 'string' ? sub : null
  } catch {
    return null
  }
}

function hold(token: string): void {
  accessToken = token
  holder = subjectOf(token)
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
 * A 401 refreshes once and retries; a failed refresh ends the session. The retry is only for the
 * person who asked: whose session it is may have changed at this renewal or at an earlier one.
 */
async function sendRenewing(path: string, init?: () => RequestInit): Promise<Response> {
  const asker = holder
  const response = await send(path, init?.())
  if (response.status !== 401) return response
  if (!(await refreshSession())) {
    onSessionExpired()
    throw new SessionExpiredError()
  }
  if (asker !== null && holder !== asker) throw new OtherUserError()
  return send(path, init?.())
}

/** GET with silent renewal. */
export async function apiGet<T>(path: string): Promise<T> {
  const response = await sendRenewing(path)
  if (!response.ok) throw await toApiError(response)
  return (await response.json()) as T
}

/** POST/PUT with the same silent renewal as GET; the error keeps the server's field errors (400). */
export async function apiSend<T>(method: 'POST' | 'PUT', path: string, body: unknown): Promise<T> {
  const response = await sendRenewing(path, () => ({
    method,
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  }))
  if (!response.ok) throw await toApiError(response)
  return (await response.json()) as T
}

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
