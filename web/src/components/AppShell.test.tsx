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
