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

const LIST = 'Liste yenilenemedi, gördükleriniz eski olabilir.'
const RECORD = 'Ayrıntı yenilenemedi, gördükleriniz eski olabilir.'

// B-35: a failed re-read keeps the old data, so the page must say that it may be old.
test.each([
  { page: 'jobs', path: '/isler', endpoint: '*/api/jobs', shown: 'İŞ-005', text: LIST },
  {
    page: 'job plan',
    path: '/isler?is=j-5',
    endpoint: '*/api/jobs/:id',
    shown: /^Gelir planı/,
    text: RECORD,
  },
  {
    page: 'collections',
    path: '/isler/tahsilat',
    endpoint: '*/api/collections',
    shown: 'İŞ-005',
    text: LIST,
  },
  { page: 'pipeline', path: '/teklifler', endpoint: '*/api/quotes', shown: /^TKF-/, text: LIST },
  {
    page: 'quote',
    path: '/teklifler?teklif=q-1',
    endpoint: '*/api/quotes/:id',
    shown: 'Sonuçlandır',
    text: RECORD,
  },
  {
    page: 'expenses',
    path: '/giderler?ay=2026-12',
    endpoint: '*/api/expenses',
    shown: 'Ofis kirası',
    text: LIST,
  },
  { page: 'users', path: '/ayarlar', endpoint: '*/api/users', shown: 'Davet et', text: LIST },
  {
    page: 'customers',
    path: '/musteriler',
    endpoint: '*/api/customers',
    shown: 'Vega Lojistik',
    text: LIST,
  },
])('B-35: $page — a failed re-read says so, and the next good one takes it back', async (c) => {
  signedInAs('Owner')
  backend.jobs = overdueJobs()
  const { user } = renderApp(c.path)
  expect((await screen.findAllByText(c.shown)).length).toBeGreaterThan(0)
  expect(screen.queryByText(c.text)).not.toBeInTheDocument()

  server.use(http.get(c.endpoint, () => HttpResponse.json({ status: 503 }, { status: 503 })))
  readAgain()
  expect(await screen.findByText(c.text)).toBeInTheDocument()
  expect(screen.getAllByText(c.shown).length).toBeGreaterThan(0)

  server.resetHandlers()
  await user.click(screen.getByRole('button', { name: 'Tekrar dene' }))
  await waitFor(() => {
    expect(screen.queryByText(c.text)).not.toBeInTheDocument()
  })
  expect(document.body).not.toHaveFocus()
  expect(screen.getAllByText(c.shown).length).toBeGreaterThan(0)
})
