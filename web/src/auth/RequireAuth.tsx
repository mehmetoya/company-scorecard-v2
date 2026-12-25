import { Navigate, Outlet, useLocation } from 'react-router'
import { strings } from '../strings.tr'
import { useAuth } from './AuthProvider'

export interface LoginRedirectState {
  from?: string
  expired?: boolean
  /** Set by SetPasswordPage (B-37). */
  passwordSaved?: boolean
}

/** Protected routes: without a session go to S-1 (or S-3), then come back here after sign-in (R-4). */
export function RequireAuth() {
  const { state } = useAuth()
  const location = useLocation()

  if (state.status === 'checking') {
    return (
      <p role="status" className="boot-status">
        {strings.shell.checkingSession}
      </p>
    )
  }

  if (state.status === 'anonymous') {
    const redirect: LoginRedirectState = {
      from: location.pathname + location.search,
      expired: state.expired,
    }
    return <Navigate to="/giris" replace state={redirect} />
  }

  // A new role starts its page afresh: nothing the old one had open stays (B-43).
  return <Outlet key={state.me.role} />
}
