import { onlineManager } from '@tanstack/react-query'
import { act, screen, waitFor, within } from '@testing-library/react'
import { delay, http, HttpResponse } from 'msw'
import { apiGet } from '../api/client'
import { backend, people } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

// B-43: the refresh cookie is the browser's, so a sign-in in another tab gives this tab the other
// person's next access token.

/** Someone else signs in in a second tab; this tab's access token has run out. */
function otherTabSignsIn(email: string) {
  backend.signedIn = people[email] ?? null
  backend.validToken = 'issued-to-the-other-tab'
}

function reconnect() {
  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
}

test('B-43: the next read of another owner shows their name and none of the first one’s data', async () => {
  signedInAs('Owner')
  renderApp('/musteriler')
  expect(await screen.findByText('Vega Lojistik')).toBeInTheDocument()
  otherTabSignsIn('kerem@kuzey.test')
  // Their list is slow to come: nothing of the first organization may fill the gap.
  server.use(
    http.get('*/api/customers', async ({ request }) => {
      if (request.headers.get('Authorization') !== `Bearer ${backend.validToken}`)
        return HttpResponse.json({ status: 401 }, { status: 401 })
      await delay(150)
      return HttpResponse.json([])
    }),
  )

  reconnect()

  expect(await screen.findByText('Kerem Kuzey (Sahip)')).toBeInTheDocument()
  expect(screen.getByText(/Kuzey Enerji A.Ş./)).toBeInTheDocument()
  expect(screen.queryByText('Selim Boreas (Sahip)')).not.toBeInTheDocument()
  expect(screen.queryByText('Vega Lojistik')).not.toBeInTheDocument()
})

test('B-43: what the first person typed is not saved in the second one’s name', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/ayarlar')
  const table = await screen.findByRole('table', { name: 'Kullanıcılar' })
  await user.click(within(table).getByRole('button', { name: 'Aslı Demir' }))
  const panel = within(screen.getByRole('region', { name: 'Aslı Demir' }))
  await user.click(panel.getByRole('button', { name: 'Aslı Demir kullanıcısını kapat' }))
  otherTabSignsIn('kerem@kuzey.test')

  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', { name: 'Kullanıcıyı kapat' }),
  )

  expect(await screen.findByText('Kerem Kuzey (Sahip)')).toBeInTheDocument()
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(backend.calls.filter((c) => c.startsWith('close'))).toEqual([])
})

test('B-43: a changed role drops what the old role had read', async () => {
  signedInAs('Owner')
  const { router } = renderApp('/musteriler')
  await screen.findByText('Vega Lojistik')
  await act(() => router.navigate('/ayarlar'))
  await screen.findByRole('table', { name: 'Kullanıcılar' })
  signedInAs('Sales')
  server.use(
    http.get('*/api/users', () =>
      HttpResponse.json({ status: 403, code: 'forbidden' }, { status: 403 }),
    ),
    http.get('*/api/customers', async () => {
      await delay('infinite')
      return HttpResponse.json([])
    }),
  )

  reconnect()
  await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' })
  await act(() => router.navigate('/musteriler'))

  await waitFor(() => expect(router.state.location.pathname).toBe('/musteriler'))
  expect(screen.queryByText('Vega Lojistik')).not.toBeInTheDocument()
})

test('B-43: the same person’s renewal changes nothing on the screen', async () => {
  signedInAs('Owner')
  renderApp('/musteriler')
  const row = await screen.findByText('Vega Lojistik')
  backend.validToken = 'rotated-on-server'

  await act(() => apiGet('/api/me'))

  expect(row).toBeInTheDocument()
})
