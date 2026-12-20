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
import { apiGet, login, logout, refreshSession, setSessionExpiredHandler } from '../api/client'
import type { Me } from '../api/types'

export type AuthState =
  | { status: 'checking' }
  | { status: 'anonymous'; expired: boolean }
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

  // A page load keeps the session (R-5): the refresh cookie renews the in-memory access token.
  useEffect(() => {
    let cancelled = false
    void (async () => {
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
    await logout()
    queryClient.clear()
    setState({ status: 'anonymous', expired: false })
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
