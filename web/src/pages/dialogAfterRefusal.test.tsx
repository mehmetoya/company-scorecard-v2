import { onlineManager } from '@tanstack/react-query'
import { act, screen, waitFor } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { backend, overdueJobs } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

const readAgain = () =>
  act(() => {
    onlineManager.setOnline(false)
    onlineManager.setOnline(true)
  })

// B-40: a 403 or 404 takes the record away, and the dialog about it must not come back by itself.
test.each([
  {
    page: 'collections',
    path: '/isler/tahsilat',
    endpoint: '*/api/collections',
    trigger: 'Tahsil edildi: İŞ-005, Kasım 2026, ₺10.000',
  },
  {
    page: 'job plan',
    path: '/isler?is=j-5',
    endpoint: '*/api/jobs/:id',
    trigger: 'Tahsil edildi: Kasım 2026, ₺10.000,00',
  },
  {
    page: 'expenses',
    path: '/giderler?ay=2026-12',
    endpoint: '*/api/expenses',
    trigger: /: Sil$/,
  },
  {
    page: 'closing a quote',
    path: '/teklifler?teklif=q-1',
    endpoint: '*/api/quotes/:id',
    trigger: 'Sonuçlandır',
  },
  {
    page: 'handing a quote over',
    path: '/teklifler?teklif=q-1',
    endpoint: '*/api/quotes/:id',
    trigger: 'Sorumluyu değiştir',
  },
])('B-40: $page — the dialog stays closed after a refusal', async (c) => {
  signedInAs('Owner')
  backend.jobs = overdueJobs()
  const { user } = renderApp(c.path)
  const [button] = await screen.findAllByRole('button', { name: c.trigger })
  if (!button) throw new Error('no button')
  await user.click(button)
  expect(screen.getByRole('dialog')).toBeInTheDocument()

  server.use(http.get(c.endpoint, () => HttpResponse.json({ status: 404 }, { status: 404 })))
  readAgain()
  await waitFor(() => {
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  server.resetHandlers()
  readAgain()
  expect((await screen.findAllByRole('button', { name: c.trigger })).length).toBeGreaterThan(0)
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
})
