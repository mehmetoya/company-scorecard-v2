import { onlineManager } from '@tanstack/react-query'
import { act, screen } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { backend } from './test/handlers'
import { renderApp, signedInAs } from './test/renderApp'
import { server } from './test/server'

test('AC-6/S-7: a viewer on a section outside their role sees the no-access page', async () => {
  signedInAs('Viewer')
  const { router } = renderApp('/teklifler')

  expect(
    await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
  ).toBeInTheDocument()
  expect(
    screen.getByText(
      'Rolünüz (Görüntüleyici) yalnız karneyi okuyabilir. Erişim gerekiyorsa kurum sahibinize başvurun.',
    ),
  ).toBeInTheDocument()
  expect(screen.getByText('Teklif Hattı', { selector: '.topbar-title' })).toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'Karneye dön' })).toHaveAttribute('href', '/')
  expect(router.state.location.pathname).toBe('/teklifler')
})

test('AC-6/R-10: a permitted but unbuilt section redirects to the scorecard', async () => {
  signedInAs('Owner')
  const { router } = renderApp('/giderler')

  expect(await screen.findByRole('heading', { name: 'Çeyreğin durumu' })).toBeInTheDocument()
  expect(router.state.location.pathname).toBe('/')
})

test('AC-6: sales may not see Giderler', async () => {
  signedInAs('Sales')
  renderApp('/giderler')

  expect(
    await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
  ).toBeInTheDocument()
})

test('an unknown address falls back to the scorecard', async () => {
  signedInAs('Owner')
  const { router } = renderApp('/yok-boyle-bir-yer')

  expect(await screen.findByRole('heading', { name: 'Çeyreğin durumu' })).toBeInTheDocument()
  expect(router.state.location.pathname).toBe('/')
})

test.each(['Sales', 'Finance', 'Viewer'] as const)(
  'spec 0007 AC-5: %s sees the no-access page on /hedefler and asks the API for nothing',
  async (role) => {
    signedInAs(role)
    renderApp('/hedefler')

    expect(
      await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
    ).toBeInTheDocument()
    expect(backend.calls.filter((c) => c.startsWith('targets'))).toEqual([])
  },
)

// Spec 0010 changes roles while people work: "try again" would never help here (was B-38).
test.each([
  ['/isler', '*/api/jobs', 'İşler'],
  ['/teklifler', '*/api/quotes', 'Teklifler'],
  ['/ayarlar', '*/api/users', 'Kullanıcılar'],
])(
  'spec 0010 AC-4: %s, refused because the role changed, becomes the no-access page',
  async (path, endpoint, table) => {
    signedInAs('Owner')
    renderApp(path)
    await screen.findByRole('table', { name: table })
    signedInAs('Viewer')
    server.use(
      http.get(endpoint, () =>
        HttpResponse.json({ status: 403, code: 'forbidden' }, { status: 403 }),
      ),
    )

    act(() => onlineManager.setOnline(false))
    act(() => onlineManager.setOnline(true))

    expect(
      await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
    ).toBeInTheDocument()
    expect(screen.queryByRole('table', { name: table })).not.toBeInTheDocument()
  },
)
