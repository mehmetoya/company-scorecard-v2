import { useQueryClient } from '@tanstack/react-query'
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from 'react'
import {
  ApiError,
  apiGet,
  clearSession,
  login,
  logout,
  SIGNED_OUT,
  refreshSession,
  retryPendingLogout,
  setSessionExpiredHandler,
  signedOutOnThisDevice,
} from '../api/client'
import type { Me } from '../api/types'

export type AuthState =
  | { status: 'checking' }
  | { status: 'anonymous'; expired: boolean; logoutFailed?: boolean }
  | { status: 'authenticated'; me: Me }

interface AuthContextValue {
  state: AuthState
  signIn: (email: string, password: string) => Promise<void>
  signOut: () => Promise<void>
}

const AuthContext = createContext<AuthContextValue | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const [state, setState] = useState<AuthState>({ status: 'checking' })

  useEffect(() => {
    setSessionExpiredHandler(() => {
      queryClient.clear()
      setState({ status: 'anonymous', expired: true })
    })
  }, [queryClient])

  // Another tab signed out on this device: this one leaves at once (spec 0002, R-7; review M-1).
  useEffect(() => {
    const onStorage = (event: StorageEvent) => {
      if (event.key !== SIGNED_OUT || event.newValue === null) return
      // Whether the server heard that sign-out is the other tab's business; this one just leaves
      // (review round 2, L-1: no S-4 warning here).
      clearSession()
      queryClient.clear()
      setState({ status: 'anonymous', expired: false })
    }
    window.addEventListener('storage', onStorage)
    return () => {
      window.removeEventListener('storage', onStorage)
    }
  }, [queryClient])

  // A read refused with 403: the role on the screen may not be this session's role any more. Ask
  // again who this is; the routes then show the no-access page by themselves (spec 0010).
  useEffect(
    () =>
      queryClient.getQueryCache().subscribe((event) => {
        if (event.type !== 'updated' || event.action.type !== 'error') return
        const error: unknown = event.action.error
        if (!(error instanceof ApiError) || error.status !== 403) return
        void apiGet<Me>('/api/me')
          .then((me) => {
            setState((current) =>
              current.status === 'authenticated' &&
              (current.me.userId !== me.userId || current.me.role !== me.role)
                ? { status: 'authenticated', me }
                : current,
            )
          })
          .catch(() => undefined)
      }),
    [queryClient],
  )

  // A page load keeps the session (R-5): the refresh cookie renews the in-memory access token —
  // unless the user signed out on this device and the server never heard it (spec 0002, R-7).
  useEffect(() => {
    let cancelled = false
    void (async () => {
      if (signedOutOnThisDevice()) {
        const done = await retryPendingLogout()
        if (!cancelled) setState({ status: 'anonymous', expired: false, logoutFailed: !done })
        return
      }
      const renewed = await refreshSession()
      const me = renewed ? await apiGet<Me>('/api/me').catch(() => null) : null
      if (!cancelled)
        setState(me ? { status: 'authenticated', me } : { status: 'anonymous', expired: false })
    })()
    return () => {
      cancelled = true
    }
  }, [])

  const signIn = useCallback(async (email: string, password: string) => {
    await login(email, password)
    const me = await apiGet<Me>('/api/me')
    setState({ status: 'authenticated', me })
  }, [])

  const signOut = useCallback(async () => {
    const done = await logout()
    queryClient.clear()
    setState({ status: 'anonymous', expired: false, logoutFailed: !done })
  }, [queryClient])

  const value = useMemo(() => ({ state, signIn, signOut }), [state, signIn, signOut])
  return <AuthContext value={value}>{children}</AuthContext>
}

export function useAuth(): AuthContextValue {
  const value = useContext(AuthContext)
  if (!value) throw new Error('useAuth outside AuthProvider')
  return value
}

export function useMe(): Me {
  const { state } = useAuth()
  if (state.status !== 'authenticated') throw new Error('useMe outside an authenticated route')
  return state.me
}
