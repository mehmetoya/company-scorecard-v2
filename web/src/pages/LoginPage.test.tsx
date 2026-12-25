import { act, screen } from '@testing-library/react'
import { PASSWORD, backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'

test('S-1: fields are labelled and the keyboard order is e-mail → password → submit', async () => {
  const { user } = renderApp('/giris')

  const email = await screen.findByLabelText('E-posta')
  await user.tab()
  expect(email).toHaveFocus()
  await user.tab()
  expect(screen.getByLabelText('Parola')).toHaveFocus()
  await user.tab()
  expect(screen.getByRole('button', { name: 'Giriş yap' })).toHaveFocus()
})

test('AC-1/AC-9: signing in with the keyboard only lands on the scorecard', async () => {
  const { user, router } = renderApp('/giris')

  await user.type(await screen.findByLabelText('E-posta'), 'SELIM@Boreas.test')
  await user.type(screen.getByLabelText('Parola'), `${PASSWORD}{Enter}`)

  expect(await screen.findByRole('heading', { name: 'Çeyreğin durumu' })).toBeInTheDocument()
  expect(router.state.location.pathname).toBe('/')
})

test('AC-2/S-2: wrong credentials give one general alert, keep the e-mail, open no session', async () => {
  const { user } = renderApp('/giris')

  await user.type(await screen.findByLabelText('E-posta'), 'selim@boreas.test')
  await user.type(screen.getByLabelText('Parola'), 'yanlis-parola')
  await user.click(screen.getByRole('button', { name: 'Giriş yap' }))

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'E-posta veya parola hatalı. Tekrar deneyin.',
  )
  expect(screen.getByLabelText('E-posta')).toHaveValue('selim@boreas.test')
  expect(screen.getByLabelText('Parola')).toHaveAttribute('aria-invalid', 'true')
  expect(backend.calls).not.toContain('me')
})

test('AC-2: an unknown e-mail gives the very same message', async () => {
  const { user } = renderApp('/giris')

  await user.type(await screen.findByLabelText('E-posta'), 'yok@boreas.test')
  await user.type(screen.getByLabelText('Parola'), PASSWORD)
  await user.click(screen.getByRole('button', { name: 'Giriş yap' }))

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'E-posta veya parola hatalı. Tekrar deneyin.',
  )
})

test('empty fields are caught before any request', async () => {
  const { user } = renderApp('/giris')

  await user.click(await screen.findByRole('button', { name: 'Giriş yap' }))

  expect(await screen.findByText('E-posta girin.')).toBeInTheDocument()
  expect(screen.getByText('Parola girin.')).toBeInTheDocument()
  expect(backend.calls).not.toContain('login')
})

test('spec 0002 AC-5/S-1: a locked account gets the lock message, the same for an unknown e-mail', async () => {
  backend.failures = { 'selim@boreas.test': 5, 'yok@boreas.test': 5 }
  const { user } = renderApp('/giris')

  await user.type(await screen.findByLabelText('E-posta'), 'selim@boreas.test')
  await user.type(screen.getByLabelText('Parola'), PASSWORD)
  await user.click(screen.getByRole('button', { name: 'Giriş yap' }))
  const known = (await screen.findByRole('alert')).textContent

  await user.clear(screen.getByLabelText('E-posta'))
  await user.type(screen.getByLabelText('E-posta'), 'yok@boreas.test')
  await user.click(screen.getByRole('button', { name: 'Giriş yap' }))

  expect(known).toBe('Çok fazla hatalı deneme. 15 dakika sonra tekrar deneyin.')
  expect(await screen.findByRole('alert')).toHaveTextContent(known)
  expect(screen.getByLabelText('E-posta')).toHaveValue('yok@boreas.test')
  expect(backend.calls).not.toContain('me')
})

test('spec 0002 AC-6/AC-9/S-2: the wait is shown on a focusable button, announced once, then lifted', async () => {
  backend.retryAfter = 3
  vi.useFakeTimers({ toFake: ['Date', 'setInterval', 'clearInterval'] })
  const { user } = renderApp('/giris')

  await user.type(await screen.findByLabelText('E-posta'), 'selim@boreas.test')
  await user.type(screen.getByLabelText('Parola'), PASSWORD)
  await user.click(screen.getByRole('button', { name: 'Giriş yap' }))

  const alert = await screen.findByRole('alert')
  expect(alert).toHaveTextContent(/^Çok fazla istek\. Biraz bekleyip tekrar deneyin\.$/)
  // The accessible name stays "Giriş yap" (review I-1); the seconds are only seen.
  const waiting = screen.getByRole('button', { name: 'Giriş yap' })
  expect(waiting).toHaveTextContent('Giriş yap — 3 sn')
  expect(waiting).toHaveAttribute('aria-disabled', 'true')
  // Not natively disabled: that would take it out of the tab order (verify round 1, L-2).
  expect(waiting).toBeEnabled()
  expect(waiting).toHaveAccessibleDescription('Çok fazla istek. Biraz bekleyip tekrar deneyin.')
  waiting.focus()
  expect(waiting).toHaveFocus()

  backend.retryAfter = null
  const logins = backend.calls.filter((c) => c === 'login').length
  await user.click(waiting)
  expect(backend.calls.filter((c) => c === 'login')).toHaveLength(logins)

  act(() => {
    vi.advanceTimersByTime(1000)
  })
  expect(waiting).toHaveTextContent('Giriş yap — 2 sn')
  expect(waiting).toHaveAccessibleName('Giriş yap')
  expect(alert).toHaveTextContent(/^Çok fazla istek\. Biraz bekleyip tekrar deneyin\.$/)
  expect(screen.queryByText('Tekrar deneyebilirsiniz.')).not.toBeInTheDocument()

  act(() => {
    vi.advanceTimersByTime(2000)
  })
  const ready = screen.getByRole('button', { name: 'Giriş yap' })
  expect(ready).not.toHaveAttribute('aria-disabled')
  expect(screen.getByText('Tekrar deneyebilirsiniz.')).toBeInTheDocument()

  await user.click(ready)
  expect(await screen.findByRole('heading', { name: 'Çeyreğin durumu' })).toBeInTheDocument()
})

test('spec 0011 AC-5 (B-19)/S-2: a no-break space keeps the seconds apart from the button text', async () => {
  backend.retryAfter = 3
  const { user } = renderApp('/giris')

  await user.type(await screen.findByLabelText('E-posta'), 'selim@boreas.test')
  await user.type(screen.getByLabelText('Parola'), PASSWORD)
  await user.click(screen.getByRole('button', { name: 'Giriş yap' }))
  await screen.findByRole('alert')

  // textContent as it is: toHaveTextContent would turn U+00A0 into a plain space.
  expect(screen.getByRole('button', { name: 'Giriş yap' }).textContent).toMatch(
    /^Giriş yap\u00a0— \d sn$/,
  )
})

test('review L-3: blocked storage does not hang the start; it counts as signed out', async () => {
  const getItem = vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
    throw new DOMException('blocked', 'SecurityError')
  })
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
    throw new DOMException('blocked', 'SecurityError')
  })
  signedInAs('Owner')

  const { router } = renderApp('/')

  expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument()
  expect(router.state.location.pathname).toBe('/giris')
  expect(getItem).toHaveBeenCalled()
  vi.restoreAllMocks()
})
