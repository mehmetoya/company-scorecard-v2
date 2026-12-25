import { screen, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { backend, overdueJobs } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

const NOT_REACHED = 'Sunucuya ulaşılamadı'

// B-31: every page says it as the scorecard and the pipeline do (spec 0011, S-1).
test.each([
  { page: 'jobs', path: '/isler', endpoint: '*/api/jobs' },
  { page: 'collections', path: '/isler/tahsilat', endpoint: '*/api/collections' },
  { page: 'expenses', path: '/giderler', endpoint: '*/api/expenses' },
  { page: 'targets', path: '/hedefler', endpoint: '*/api/targets' },
  { page: 'users', path: '/ayarlar', endpoint: '*/api/users' },
  { page: 'customers', path: '/musteriler', endpoint: '*/api/customers' },
])('B-31: $page — an unreachable server is named, without a support code', async (c) => {
  server.use(http.get(c.endpoint, () => new HttpResponse(null, { status: 502 }), { once: true }))
  signedInAs('Owner')
  const { user } = renderApp(c.path)

  const alert = await screen.findByRole('alert')
  expect(within(alert).getByRole('heading', { name: NOT_REACHED })).toBeInTheDocument()
  expect(alert).toHaveTextContent('İnternet bağlantınızı kontrol edip tekrar deneyin.')
  expect(alert).not.toHaveTextContent(/kod/i)

  await user.click(within(alert).getByRole('button', { name: 'Tekrar dene' }))
  await vi.waitFor(() => {
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})

test.each([
  {
    page: 'job plan',
    path: '/isler?is=j-5',
    endpoint: '*/api/jobs/:id',
    text: 'Gelir planı yüklenemedi.',
  },
  {
    page: 'plan form',
    path: '/isler/j-5/plan',
    endpoint: '*/api/jobs/:id',
    text: 'Gelir planı yüklenemedi.',
  },
  {
    page: 'expense form',
    path: '/giderler/e-2/duzenle',
    endpoint: '*/api/expenses/:id',
    text: 'Gider formu yüklenemedi.',
  },
  {
    page: 'quote panel',
    path: '/teklifler?teklif=q-1',
    endpoint: '*/api/quotes/:id',
    text: 'Teklif yüklenemedi.',
  },
  {
    page: 'draft form',
    path: '/teklifler/q-1/duzenle',
    endpoint: '*/api/quotes/:id',
    text: 'Teklif yüklenemedi.',
  },
  {
    page: 'revision form',
    path: '/teklifler/q-1/revizyon',
    endpoint: '*/api/quotes/:id',
    text: 'Teklif yüklenemedi.',
  },
])('B-31: $page — says what is missing and why', async (c) => {
  let answer = () => new HttpResponse(null, { status: 502 })
  server.use(http.get(c.endpoint, () => answer()))
  signedInAs('Owner')
  backend.jobs = overdueJobs()
  const { unmount } = renderApp(c.path)
  const alert = await screen.findByRole('alert')
  expect(alert).toHaveTextContent(c.text)
  expect(alert).toHaveTextContent(NOT_REACHED)
  unmount()

  // An error of the API itself is not that.
  answer = () => new HttpResponse('{"status":500,"traceId":"iz-1"}', { status: 500 })
  renderApp(c.path)
  const second = await screen.findByRole('alert')
  expect(second).toHaveTextContent(c.text)
  expect(second).not.toHaveTextContent(NOT_REACHED)
})

test('B-31: the projection names an unreachable server too', async () => {
  server.use(
    http.get('*/api/scorecard/projection', () => new HttpResponse(null, { status: 502 }), {
      once: true,
    }),
  )
  signedInAs('Owner')
  const { user } = renderApp('/')
  const alert = await screen.findByRole('alert')
  expect(within(alert).getByRole('heading', { name: NOT_REACHED })).toBeInTheDocument()
  await user.click(within(alert).getByRole('button', { name: 'Projeksiyonu yeniden yükle' }))
  await vi.waitFor(() => {
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})

// A tab in what was pasted (two Excel cells) is refused by the API, and the box would go with the list.
test.each([
  { page: 'pipeline', path: '/teklifler', call: 'quotes?q=TKF+Vega' },
  { page: 'jobs', path: '/isler', call: 'jobs?q=TKF+Vega' },
])('B-32: $page — a pasted tab is searched as a space', async (c) => {
  signedInAs('Owner')
  const { user } = renderApp(c.path)
  await user.click(await screen.findByLabelText('Ara'))
  await user.paste(' TKF\t\u0000 Vega\t')
  await vi.waitFor(() => {
    expect(backend.calls).toContain(c.call)
  })
})

test('B-32: the quote search takes no more than the API does', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler')
  const box = await screen.findByLabelText('Ara')
  await user.click(box)
  await user.paste('a'.repeat(201))
  expect(box).toHaveValue('a'.repeat(200))
})
