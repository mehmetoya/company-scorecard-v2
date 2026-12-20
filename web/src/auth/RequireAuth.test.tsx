import { screen } from '@testing-library/react'
import { PASSWORD } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'

test('AC-1/R-4: a protected address without a session shows S-1, then returns there after sign-in', async () => {
  const { user, router } = renderApp('/teklifler')

  expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument()
  expect(router.state.location.pathname).toBe('/giris')
  expect(screen.queryByRole('alert')).not.toBeInTheDocument()

  await user.type(screen.getByLabelText('E-posta'), 'deniz@boreas.test')
  await user.type(screen.getByLabelText('Parola'), `${PASSWORD}{Enter}`)

  // Deniz (Viewer) is back on the address asked for: /teklifler, which is S-7 for that role.
  expect(
    await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
  ).toBeInTheDocument()
  expect(router.state.location.pathname).toBe('/teklifler')
})

test('R-5: a page load with a live refresh cookie keeps the session without asking', async () => {
  signedInAs('Owner')
  renderApp('/')

  expect(await screen.findByRole('heading', { name: 'Çeyreğin durumu' })).toBeInTheDocument()
})
