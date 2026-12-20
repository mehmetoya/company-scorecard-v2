import { screen } from '@testing-library/react'
import { PASSWORD, backend } from '../test/handlers'
import { renderApp } from '../test/renderApp'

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
