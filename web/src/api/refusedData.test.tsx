import { onlineManager } from '@tanstack/react-query'
import { act, screen, waitFor } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

async function readAgain(endpoint: string, status: number) {
  const reads = vi.fn()
  server.use(
    http.get(endpoint, () => {
      reads()
      return HttpResponse.json({ status }, { status })
    }),
  )
  act(() => {
    onlineManager.setOnline(false)
    onlineManager.setOnline(true)
  })
  await waitFor(() => {
    expect(reads).toHaveBeenCalled()
  })
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)))
}

// B-36: the 5xx after a refusal knows nothing new; the refused data must not come back with it.
test('B-36: a list the server refused stays away when the next read fails', async () => {
  signedInAs('Owner')
  renderApp('/isler')
  await screen.findByRole('table', { name: 'İşler' })

  await readAgain('*/api/jobs', 403)
  expect(screen.queryByRole('table', { name: 'İşler' })).not.toBeInTheDocument()
  await readAgain('*/api/jobs', 500)

  expect(screen.queryByRole('table', { name: 'İşler' })).not.toBeInTheDocument()
  expect(screen.getByRole('alert')).toBeInTheDocument()
})

test('B-36: a quote that was gone stays away when the next read fails', async () => {
  signedInAs('Owner')
  renderApp('/teklifler?teklif=q-1')
  await screen.findByRole('region', { name: 'TKF-2026-001 — revizyon zinciri' })

  await readAgain('*/api/quotes/:id', 404)
  await readAgain('*/api/quotes/:id', 503)

  expect(screen.queryByRole('button', { name: 'Sonuçlandır' })).not.toBeInTheDocument()
})

test('B-36: a fault without a refusal still keeps the data', async () => {
  signedInAs('Owner')
  renderApp('/isler')
  await screen.findByRole('table', { name: 'İşler' })

  await readAgain('*/api/jobs', 500)
  await readAgain('*/api/jobs', 503)

  expect(screen.getByRole('table', { name: 'İşler' })).toBeInTheDocument()
})
