import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useState } from 'react'
import { useForm } from 'react-hook-form'
import { Navigate, useLocation } from 'react-router'
import { z } from 'zod'
import { ApiError, RateLimitedError } from '../api/client'
import { useAuth } from '../auth/AuthProvider'
import type { LoginRedirectState } from '../auth/RequireAuth'
import { Brand } from '../components/Brand'
import { strings } from '../strings.tr'

const t = strings.login

const schema = z.object({
  email: z.string().trim().min(1, t.emailRequired).pipe(z.email(t.emailInvalid)),
  password: z.string().min(1, t.passwordRequired),
})

type FormValues = z.input<typeof schema>

type Failure = 'invalid' | 'locked' | 'rateLimited' | 'unexpected' | null

export function LoginPage() {
  const { state, signIn } = useAuth()
  const location = useLocation()
  const redirect = (location.state ?? {}) as LoginRedirectState
  const [failure, setFailure] = useState<Failure>(null)
  const [lockedDetail, setLockedDetail] = useState<string | null>(null)
  // S-2: seconds left before the next attempt; the button says it, the alert does not repeat it.
  const [waitSeconds, setWaitSeconds] = useState(0)
  const [canRetryAnnounced, setCanRetryAnnounced] = useState(false)
  const waiting = waitSeconds > 0

  useEffect(() => {
    if (!waiting) return
    const timer = setInterval(() => {
      setWaitSeconds((s) => {
        if (s <= 1) {
          setCanRetryAnnounced(true)
          return 0
        }
        return s - 1
      })
    }, 1000)
    return () => {
      clearInterval(timer)
    }
  }, [waiting])
  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues: { email: '', password: '' },
  })

  if (state.status === 'authenticated') return <Navigate to={redirect.from ?? '/'} replace />

  const expired =
    failure === null &&
    (redirect.expired === true || (state.status === 'anonymous' && state.expired))
  const logoutFailed =
    failure === null && state.status === 'anonymous' && state.logoutFailed === true

  const onSubmit = handleSubmit(async (values) => {
    if (waiting) return
    setFailure(null)
    setCanRetryAnnounced(false)
    try {
      await signIn(values.email.trim(), values.password)
    } catch (error) {
      if (error instanceof RateLimitedError) {
        setWaitSeconds(error.retryAfterSeconds)
        setFailure('rateLimited')
      } else if (error instanceof ApiError && error.code === 'account_locked') {
        // Spec 0002, R-5: the same message whether or not the account exists.
        setLockedDetail(error.detail ?? null)
        setFailure('locked')
      } else {
        // R-3: one message whatever was wrong; the e-mail stays, the session stays closed.
        setFailure(
          error instanceof ApiError && (error.status === 401 || error.status === 400)
            ? 'invalid'
            : 'unexpected',
        )
      }
    }
  })

  return (
    <div className="login">
      <aside className="login-hero">
        <Brand />
        <div className="login-pitch">
          <h1>{t.tagline}</h1>
          <p>{t.pitch}</p>
        </div>
        <p className="login-note">{t.vatNote}</p>
      </aside>
      <div className="login-form-wrap">
        <form className="login-form" noValidate onSubmit={(e) => void onSubmit(e)}>
          <div className="stack-6">
            <h2 className="login-title">{t.title}</h2>
            <p className="muted">{t.subtitle}</p>
          </div>
          {failure === 'invalid' && (
            <div role="alert" className="alert alert-error">
              {t.invalidCredentials}
            </div>
          )}
          {failure === 'locked' && (
            <div role="alert" className="alert alert-error">
              {lockedDetail ?? t.locked}
            </div>
          )}
          {failure === 'rateLimited' && (
            <div role="alert" id="rate-limit-message" className="alert alert-warning">
              {t.rateLimited}
            </div>
          )}
          {logoutFailed && (
            <div role="status" className="alert alert-warning">
              {t.logoutFailed}
            </div>
          )}
          {failure === 'unexpected' && (
            <div role="alert" className="alert alert-error">
              {t.unexpected}
            </div>
          )}
          {failure === null && redirect.passwordSaved && (
            <div role="status" className="alert alert-ok">
              {t.passwordSaved}
            </div>
          )}
          {expired && (
            <div role="alert" className="alert alert-info">
              {t.sessionExpired}
            </div>
          )}
          <div className="field">
            <label htmlFor="email">{t.email}</label>
            <input
              id="email"
              type="email"
              autoComplete="username"
              placeholder={t.emailPlaceholder}
              aria-invalid={errors.email ? true : undefined}
              aria-describedby={errors.email ? 'email-error' : undefined}
              {...register('email')}
            />
            {errors.email && (
              <span id="email-error" className="field-error">
                {errors.email.message}
              </span>
            )}
          </div>
          <div className="field">
            <label htmlFor="password">{t.password}</label>
            <input
              id="password"
              type="password"
              autoComplete="current-password"
              aria-invalid={errors.password || failure === 'invalid' ? true : undefined}
              aria-describedby={
                errors.password
                  ? 'password-error'
                  : failure === 'invalid'
                    ? 'password-hint'
                    : undefined
              }
              {...register('password')}
            />
            {errors.password && (
              <span id="password-error" className="field-error">
                {errors.password.message}
              </span>
            )}
            {!errors.password && failure === 'invalid' && (
              <span id="password-hint" className="field-error">
                {t.passwordKept}
              </span>
            )}
          </div>
          <button
            type="submit"
            className="button-primary button-block"
            disabled={isSubmitting}
            // Waiting keeps the button focusable (aria-disabled), with the reason attached.
            aria-disabled={waiting ? true : undefined}
            aria-describedby={waiting ? 'rate-limit-message' : undefined}
          >
            {waiting ? (
              <>
                {t.submit}
                {/* The name stays "Giriş yap": the seconds are seen, not announced (review I-1). */}
                <span aria-hidden="true">{t.waitSuffix(waitSeconds)}</span>
              </>
            ) : isSubmitting ? (
              t.submitting
            ) : (
              t.submit
            )}
          </button>
          <p role="status" className="visually-hidden">
            {canRetryAnnounced ? t.canRetry : ''}
          </p>
          <p className="small muted">{t.noAccount}</p>
        </form>
      </div>
    </div>
  )
}
