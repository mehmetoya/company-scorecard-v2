import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { ApiError, RateLimitedError } from '../api/client'
import type { LinkView } from '../api/types'
import { openLink, setPassword } from '../api/users'
import { useAuth } from '../auth/AuthProvider'
import type { LoginRedirectState } from '../auth/RequireAuth'
import { Brand } from '../components/Brand'
import { strings } from '../strings.tr'

const t = strings.setPassword
const MIN_LENGTH = 10

type State =
  | { status: 'checking' }
  | { status: 'invalid' }
  | { status: 'failed'; message: string }
  | { status: 'open'; view: LinkView }

const isInvalidLink = (error: unknown) => error instanceof ApiError && error.code === 'link_invalid'

const messageOf = (error: unknown) =>
  error instanceof RateLimitedError ? t.rateLimited(error.retryAfterSeconds) : t.failed

function Layout({ children }: { children: ReactNode }) {
  return (
    <div className="login">
      <aside className="login-hero">
        <Brand />
        <div className="login-pitch">
          <p className="login-tagline">{strings.login.tagline}</p>
          <p>{strings.login.pitch}</p>
        </div>
        <p className="login-note">{strings.login.vatNote}</p>
      </aside>
      <main className="login-form-wrap">{children}</main>
    </div>
  )
}

/** S-5: unknown, expired and used links read the same (R-7). */
function InvalidLink() {
  const navigate = useNavigate()
  const heading = useRef<HTMLHeadingElement>(null)
  useEffect(() => {
    heading.current?.focus()
  }, [])
  return (
    <div className="login-form">
      <h1 ref={heading} tabIndex={-1} className="login-title">
        {t.invalidTitle}
      </h1>
      <p className="muted">{t.invalidBody}</p>
      <button
        type="button"
        className="button-primary button-block"
        onClick={() => void navigate('/giris', { replace: true })}
      >
        {t.toLogin}
      </button>
    </div>
  )
}

/** S-4, for an invitation and for a reset. */
function PasswordForm({
  view,
  linkKey,
  onInvalid,
}: {
  view: LinkView
  linkKey: string
  onInvalid: () => void
}) {
  const { state, signOut } = useAuth()
  const navigate = useNavigate()
  const [password, setPasswordText] = useState('')
  const [repeat, setRepeat] = useState('')
  const [errors, setErrors] = useState<{ password?: string; repeat?: string }>({})
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const invitation = view.purpose === 'Invitation'

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    const found: { password?: string; repeat?: string } = {}
    if (password.length < MIN_LENGTH) found.password = t.tooShort
    else if (repeat !== password) found.repeat = t.mismatch
    setErrors(found)
    setFailure(null)
    if (found.password || found.repeat) return
    setBusy(true)
    try {
      await setPassword(linkKey, password)
    } catch (error) {
      if (isInvalidLink(error)) return onInvalid()
      const refused = error instanceof ApiError ? error.fields.password?.[0] : undefined
      if (refused) setErrors({ password: refused })
      else setFailure(messageOf(error))
      setBusy(false)
      return
    }
    // Whoever was signed in on this browser leaves: the next sign-in is the link's owner's.
    if (state.status !== 'anonymous') await signOut()
    const saved: LoginRedirectState = { passwordSaved: true }
    await navigate('/giris', { replace: true, state: saved })
  }

  return (
    <form className="login-form" noValidate onSubmit={(e) => void submit(e)}>
      <div className="stack-6">
        <h1 className="login-title">{invitation ? t.invitationTitle : t.resetTitle}</h1>
        <p className="muted small">
          {invitation
            ? t.invitationBody(view.invitedBy, view.organizationName, strings.roles[view.role])
            : t.resetBody}
        </p>
      </div>
      {failure && (
        <div role="alert" className="alert alert-error">
          {failure}
        </div>
      )}
      <div className="field">
        <label htmlFor="link-email">{t.email}</label>
        <input id="link-email" type="email" autoComplete="username" readOnly value={view.email} />
      </div>
      <div className="field">
        <label htmlFor="new-password">{t.password}</label>
        <input
          id="new-password"
          type="password"
          autoComplete="new-password"
          value={password}
          onChange={(e) => setPasswordText(e.target.value)}
          aria-invalid={errors.password ? true : undefined}
          aria-describedby={
            errors.password ? 'new-password-error new-password-hint' : 'new-password-hint'
          }
        />
        {errors.password && (
          <span id="new-password-error" className="field-error">
            {errors.password}
          </span>
        )}
        <span id="new-password-hint" className="small muted">
          {t.passwordHint}
        </span>
      </div>
      <div className="field">
        <label htmlFor="repeat-password">{t.repeat}</label>
        <input
          id="repeat-password"
          type="password"
          autoComplete="new-password"
          value={repeat}
          onChange={(e) => setRepeat(e.target.value)}
          aria-invalid={errors.repeat ? true : undefined}
          aria-describedby={errors.repeat ? 'repeat-password-error' : undefined}
        />
        {errors.repeat && (
          <span id="repeat-password-error" className="field-error">
            {errors.repeat}
          </span>
        )}
      </div>
      <button type="submit" className="button-primary button-block" disabled={busy}>
        {invitation ? t.activate : t.change}
      </button>
    </form>
  )
}

function LinkedPassword({ linkKey }: { linkKey: string }) {
  const [state, setState] = useState<State>({ status: linkKey ? 'checking' : 'invalid' })
  const checking = state.status === 'checking'

  useEffect(() => {
    if (!checking) return
    let cancelled = false
    openLink(linkKey).then(
      (view) => {
        if (!cancelled) setState({ status: 'open', view })
      },
      (error: unknown) => {
        if (cancelled) return
        setState(
          isInvalidLink(error)
            ? { status: 'invalid' }
            : { status: 'failed', message: messageOf(error) },
        )
      },
    )
    return () => {
      cancelled = true
    }
  }, [checking, linkKey])

  switch (state.status) {
    case 'checking':
      return (
        <p role="status" className="muted">
          {t.checking}
        </p>
      )
    case 'invalid':
      return <InvalidLink />
    case 'failed':
      return (
        <div className="login-form">
          <div role="alert" className="alert alert-error">
            {state.message}
          </div>
          <button
            type="button"
            className="button-primary button-block"
            onClick={() => setState({ status: 'checking' })}
          >
            {t.retry}
          </button>
        </div>
      )
    case 'open':
      return (
        <PasswordForm
          view={state.view}
          linkKey={linkKey}
          onInvalid={() => setState({ status: 'invalid' })}
        />
      )
  }
}

/**
 * Behind a one-time link (spec 0010, R-3, R-5), for an invitation and a password reset alike; the
 * server says which. The key is read from the address's fragment, which never leaves the browser.
 */
export function SetPasswordPage() {
  const key = useLocation().hash.slice(1)
  return (
    <Layout>
      <LinkedPassword key={key} linkKey={key} />
    </Layout>
  )
}
