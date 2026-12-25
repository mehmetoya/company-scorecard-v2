import { screen } from '@testing-library/react'
import type * as SectionsModule from './sections'
import { backend } from './test/handlers'
import { renderApp, signedInAs } from './test/renderApp'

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

describe('AC-6/R-10: a permitted but unbuilt section', () => {
  // Its own section: the expectation holds whichever real sections are built (spec 0008, R-12).
  async function renderWithUnbuilt() {
    vi.resetModules()
    vi.doMock('./sections', async (original) => {
      const actual = await original<typeof SectionsModule>()
      const unbuilt = { key: 'ayarlar', path: '/yapilmamis', roles: ['Owner'], built: false }
      return { ...actual, sections: [...actual.sections, unbuilt] }
    })
    const app = await import('./test/renderApp')
    return app.renderApp('/yapilmamis')
  }

  afterEach(() => {
    vi.doUnmock('./sections')
    vi.resetModules()
  })

  test('redirects to the scorecard', async () => {
    signedInAs('Owner')
    const { router } = await renderWithUnbuilt()

    expect(await screen.findByRole('heading', { name: 'Çeyreğin durumu' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/')
  })

  test('is a real route: a role outside it gets the no-access page, not the redirect', async () => {
    signedInAs('Viewer')
    const { router } = await renderWithUnbuilt()

    expect(
      await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
    ).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/yapilmamis')
  })
})

test('AC-6: sales may not see Giderler', async () => {
  signedInAs('Sales')
  renderApp('/giderler')

  expect(
    await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
  ).toBeInTheDocument()
})

test.each([
  ['Sales', '/giderler/yeni'],
  ['Sales', '/giderler/e-1/duzenle'],
  ['Viewer', '/giderler'],
  ['Viewer', '/giderler/yeni'],
  ['Viewer', '/giderler/e-1/duzenle'],
] as const)('spec 0008 AC-6: %s may not open %s', async (role, path) => {
  signedInAs(role)
  renderApp(path)

  expect(
    await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
  ).toBeInTheDocument()
})

test('spec 0008 AC-6: finance opens Giderler and its form', async () => {
  signedInAs('Finance')
  const { user } = renderApp('/giderler')

  await user.click(await screen.findByRole('link', { name: 'Yeni gider' }))
  expect(await screen.findByRole('heading', { name: 'Yeni gider' })).toBeInTheDocument()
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
