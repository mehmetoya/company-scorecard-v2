// The only place that talks to the API. The access token lives in memory only (docs/security.md);
// the refresh token is an HttpOnly cookie the browser sends to /api/auth on its own.

export class ApiError extends Error {
  readonly status: number
  readonly code: string | undefined
  readonly traceId: string | undefined

  constructor(status: number, code?: string, traceId?: string) {
    super(`API ${status}${code ? ` ${code}` : ''}`)
    this.name = 'ApiError'
    this.status = status
    this.code = code
    this.traceId = traceId
  }
}

/** Thrown when the session cannot be renewed: the user must sign in again (S-3). */
export class SessionExpiredError extends Error {
  constructor() {
    super('session expired')
    this.name = 'SessionExpiredError'
  }
}

let accessToken: string | null = null
let refreshing: Promise<boolean> | null = null
let onSessionExpired: () => void = () => {}

export function setSessionExpiredHandler(handler: () => void): void {
  onSessionExpired = handler
}

export function clearSession(): void {
  accessToken = null
}

export function hasAccessToken(): boolean {
  return accessToken !== null
}

const url = (path: string) => new URL(path, window.location.origin)

async function toApiError(response: Response): Promise<ApiError> {
  try {
    const body = (await response.json()) as { code?: string; traceId?: string }
    return new ApiError(response.status, body.code, body.traceId)
  } catch {
    return new ApiError(response.status)
  }
}

/** One refresh at a time: concurrent 401s wait for the same renewal. */
export function refreshSession(): Promise<boolean> {
  refreshing ??= (async () => {
    try {
      const response = await fetch(url('/api/auth/refresh'), {
        method: 'POST',
        credentials: 'same-origin',
      })
      if (!response.ok) {
        accessToken = null
        return false
      }
      accessToken = ((await response.json()) as { accessToken: string }).accessToken
      return true
    } catch {
      accessToken = null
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

/** GET with silent renewal: a 401 refreshes once and retries; a failed refresh ends the session. */
export async function apiGet<T>(path: string): Promise<T> {
  let response = await send(path)
  if (response.status === 401) {
    if (!(await refreshSession())) {
      onSessionExpired()
      throw new SessionExpiredError()
    }
    response = await send(path)
  }
  if (!response.ok) throw await toApiError(response)
  return (await response.json()) as T
}

export async function login(email: string, password: string): Promise<void> {
  const response = await fetch(url('/api/auth/login'), {
    method: 'POST',
    credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email, password }),
  })
  if (!response.ok) throw await toApiError(response)
  accessToken = ((await response.json()) as { accessToken: string }).accessToken
}

export async function logout(): Promise<void> {
  accessToken = null
  try {
    await fetch(url('/api/auth/logout'), { method: 'POST', credentials: 'same-origin' })
  } catch {
    // The token is already gone from memory; the server revokes the cookie when it is reachable.
  }
}
