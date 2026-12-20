import { screen, waitFor } from '@testing-library/react'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'

test('AC-1: the header shows the user name and role, the menu foot shows the organization', async () => {
  signedInAs('Owner')
  renderApp('/')

  expect(await screen.findByText('Selim Boreas (Sahip)')).toBeInTheDocument()
  expect(screen.getByRole('navigation', { name: 'Ana menü' })).toHaveTextContent(
    'Boreas Mühendislik A.Ş.',
  )
})

test('AC-8: Çıkış returns to S-1; the scorecard address asks for sign-in again', async () => {
  signedInAs('Owner')
  const { user, router } = renderApp('/')

  await user.click(await screen.findByRole('button', { name: 'Çıkış' }))

  expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument()
  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  expect(backend.calls).toContain('logout')

  await router.navigate('/')
  await waitFor(() => expect(router.state.location.pathname).toBe('/giris'))
  expect(screen.getByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument()
  expect(screen.queryByText('Çeyreğin durumu')).not.toBeInTheDocument()
})

test('S-8: the menu button opens and closes the drawer', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/')

  const toggle = await screen.findByRole('button', { name: 'Menüyü aç' })
  expect(toggle).toHaveAttribute('aria-expanded', 'false')
  await user.click(toggle)
  expect(screen.getByRole('button', { name: 'Menüyü kapat', expanded: true })).toBeInTheDocument()
  await user.keyboard('{Escape}')
  expect(screen.getByRole('button', { name: 'Menüyü aç' })).toHaveAttribute(
    'aria-expanded',
    'false',
  )
})

test('spec 0002 AC-7/S-4: a failed sign-out still ends the session here, also after a reload', async () => {
  signedInAs('Owner')
  backend.logoutFails = true
  const first = renderApp('/')

  await first.user.click(await screen.findByRole('button', { name: 'Çıkış' }))

  expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument()
  expect(
    screen.getByText(/Çıkış sunucuya iletilemedi; bu cihazda oturum kapatıldı\./),
  ).toHaveAttribute('role', 'status')

  // A reload: the refresh cookie is still there, yet the scorecard does not open.
  first.unmount()
  const refreshesBefore = backend.calls.filter((c) => c === 'refresh').length
  const second = renderApp('/')

  await waitFor(() => expect(second.router.state.location.pathname).toBe('/giris'))
  expect(await screen.findByText(/Çıkış sunucuya iletilemedi/)).toBeInTheDocument()
  expect(screen.queryByText('Çeyreğin durumu')).not.toBeInTheDocument()
  expect(backend.calls.filter((c) => c === 'refresh')).toHaveLength(refreshesBefore)
})

test('spec 0002 AC-7: the next load retries the sign-out; once it gets through the warning goes', async () => {
  signedInAs('Owner')
  backend.logoutFails = true
  const first = renderApp('/')
  await first.user.click(await screen.findByRole('button', { name: 'Çıkış' }))
  await screen.findByText(/Çıkış sunucuya iletilemedi/)
  first.unmount()

  backend.logoutFails = false
  const second = renderApp('/')

  await waitFor(() => expect(second.router.state.location.pathname).toBe('/giris'))
  await waitFor(() => expect(backend.cookie).toBe(false))
  expect(screen.queryByText(/Çıkış sunucuya iletilemedi/)).not.toBeInTheDocument()
})

test('review M-1: another tab signing out on this device ends this tab at once', async () => {
  signedInAs('Owner')
  renderApp('/')
  await screen.findByText('Selim Boreas (Sahip)')

  // What the other tab's sign-out leaves behind, as this tab sees it.
  localStorage.setItem('sk_signed_out', '1')
  window.dispatchEvent(new StorageEvent('storage', { key: 'sk_signed_out', newValue: '1' }))

  expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument()
  expect(screen.queryByText('Çeyreğin durumu')).not.toBeInTheDocument()

  // The other tab's sign-out went through (flag cleared): no failure warning here (round 2, L-1).
  localStorage.removeItem('sk_signed_out')
  window.dispatchEvent(new StorageEvent('storage', { key: 'sk_signed_out', newValue: null }))
  expect(screen.queryByText(/Çıkış sunucuya iletilemedi/)).not.toBeInTheDocument()
})
