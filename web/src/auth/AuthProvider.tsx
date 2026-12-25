import { useQueryClient } from '@tanstack/react-query'
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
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
  setOtherUserHandler,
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
  const shownMe = useRef<Me | null>(null)
  useEffect(() => {
    shownMe.current = state.status === 'authenticated' ? state.me : null
  }, [state])

  useEffect(() => {
    setSessionExpiredHandler(() => {
      queryClient.clear()
      setState({ status: 'anonymous', expired: true })
    })
  }, [queryClient])

  // Another tab signed in as someone else, and this tab's renewal handed it their session (B-43).
  // Everything read or typed here was the first person's: it leaves the screen before the second
  // person's name comes.
  useEffect(() => {
    setOtherUserHandler(() => {
      queryClient.clear()
      setState({ status: 'checking' })
      const settle = (next: AuthState) =>
        setState((current) => (current.status === 'checking' ? next : current))
      void apiGet<Me>('/api/me').then(
        (me) => settle({ status: 'authenticated', me }),
        () => settle({ status: 'anonymous', expired: true }),
      )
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
            const shown = shownMe.current
            if (!shown || (shown.userId === me.userId && shown.role === me.role)) return
            // What the old role had read is not the new one's to see (B-43).
            queryClient.clear()
            setState({ status: 'authenticated', me })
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

  const signIn = useCallback(
    async (email: string, password: string) => {
      await login(email, password)
      // Whatever an earlier session left behind is not this person's (B-43).
      queryClient.clear()
      const me = await apiGet<Me>('/api/me')
      setState({ status: 'authenticated', me })
    },
    [queryClient],
  )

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
