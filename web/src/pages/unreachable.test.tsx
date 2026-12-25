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
