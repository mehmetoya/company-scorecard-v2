import { act, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import type { QuoteDetail } from '../api/types'
import { TRACE_ID, backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

const activeLink = {
  createdByName: 'Aslı Demir',
  createdAt: '2026-12-25T13:05:00Z',
  expiresAt: '2027-01-15T13:05:00Z',
}

/** Aslı's first quote as sent and still valid, with whatever the test adds. */
function sentQuote(changes: Partial<QuoteDetail> = {}) {
  const quote = backend.quotes.find((q) => q.id === 'q-1')
  if (!quote) throw new Error('no sample quote')
  quote.status = 'Sent'
  for (const r of quote.revisions) r.sentAt ??= '2026-12-19T08:00:00Z'
  Object.assign(quote, changes)
}

const panel = () => screen.findByRole('region', { name: 'TKF-2026-001 — revizyon zinciri' })

test('AC-1/S-1: a new link is shown once, can be copied, and is forgotten when the dialog closes', async () => {
  sentQuote()
  signedInAs('Sales')
  const { user } = renderApp('/teklifler?teklif=q-1')

  await user.click(
    await within(await panel()).findByRole('button', { name: 'Onay bağlantısı oluştur' }),
  )

  const dialog = await screen.findByRole('dialog', { name: 'Onay bağlantısı hazır' })
  expect(dialog).toHaveTextContent('TKF-2026-001 · Depo Otomasyon · R1 · ₺395.000')
  expect(dialog).toHaveTextContent(
    'Bu bağlantı yalnız şimdi gösterilir. Kopyalayıp müşteriye kendiniz iletin.',
  )
  expect(dialog).toHaveTextContent(
    '15.01.2027 16.05 tarihine kadar, 21 gün geçerli. Bağlantıyı bilen herkes teklifi görüp onaylayabilir.',
  )
  // The key is in the fragment, which never reaches a server.
  const link = `${window.location.origin}/onay#anahtar-1`
  expect(within(dialog).getByRole('textbox', { name: 'Müşteri bağlantısı' })).toHaveValue(link)

  await user.click(within(dialog).getByRole('button', { name: 'Kopyala' }))
  expect(await within(dialog).findByText('Bağlantı kopyalandı.')).toBeInTheDocument()
  expect(await navigator.clipboard.readText()).toBe(link)

  await user.click(within(dialog).getByRole('button', { name: 'Kapat' }))
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  expect(document.body.innerHTML).not.toContain('anahtar-1')
  const renew = within(await panel()).getByRole('button', { name: 'Yeni bağlantı oluştur' })
  expect(renew).toHaveFocus()
})

test('AC-1/S-1: when the browser refuses to copy, the link is selected to copy by hand', async () => {
  sentQuote()
  signedInAs('Sales')
  const { user } = renderApp('/teklifler?teklif=q-1')
  vi.spyOn(navigator.clipboard, 'writeText').mockRejectedValue(new Error('denied'))

  await user.click(await screen.findByRole('button', { name: 'Onay bağlantısı oluştur' }))
  await user.click(await screen.findByRole('button', { name: 'Kopyala' }))

  expect(
    await screen.findByText('Kopyalanamadı. Bağlantı seçildi; elle kopyalayın.'),
  ).toBeInTheDocument()
  const input = screen.getByRole<HTMLInputElement>('textbox', { name: 'Müşteri bağlantısı' })
  expect(input.selectionEnd).toBe(input.value.length)
  expect(input.selectionStart).toBe(0)
})

test('AC-2/S-2: the active link shows its dates and creator; it can be renewed and revoked', async () => {
  sentQuote({ approvalLink: activeLink })
  signedInAs('Sales')
  const { user } = renderApp('/teklifler?teklif=q-1')

  const box = await screen.findByRole('region', { name: 'Müşteri onay bağlantısı etkin' })
  expect(box).toHaveTextContent(
    'Son geçerlilik 15.01.2027 16.05 · oluşturan Aslı Demir, 25.12.2026',
  )
  expect(box).toHaveTextContent(
    'Bağlantı yeniden gösterilemez. Kaybolduysa yenisini oluşturun; eskisi hemen geçersiz olur.',
  )

  await user.click(within(box).getByRole('button', { name: 'Yeni bağlantı oluştur' }))
  await user.click(await screen.findByRole('button', { name: 'Kapat' }))
  await user.click(screen.getByRole('button', { name: 'Bağlantıyı iptal et' }))

  const message = await screen.findByText('Bağlantı iptal edildi; artık açılmaz.')
  await waitFor(() => expect(message).toHaveFocus())
  expect(
    screen.queryByRole('region', { name: 'Müşteri onay bağlantısı etkin' }),
  ).not.toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Onay bağlantısı oluştur' })).toBeInTheDocument()
  expect(backend.calls).toContain('link-create q-1')
  expect(backend.calls).toContain('link-revoke q-1')
})

test('AC-1: a link is offered only for a sent quote that is still valid; an old one can still be revoked', async () => {
  sentQuote({ status: 'InRevision', approvalLink: activeLink })
  signedInAs('Owner')
  const { user } = renderApp('/teklifler?teklif=q-1')

  expect(await screen.findByRole('button', { name: 'Bağlantıyı iptal et' })).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Yeni bağlantı oluştur' })).not.toBeInTheDocument()
  // No advice to make a new one where none can be made.
  expect(screen.getByText('Bağlantı yeniden gösterilemez.')).toBeInTheDocument()
  expect(screen.queryByText(/yenisini oluşturun/)).not.toBeInTheDocument()

  // Expired, lost and draft quotes without a link.
  for (const [title, number] of [
    ['Hat Modernizasyonu', '002'],
    ['Enerji İzleme', '003'],
    ['Saha Veri Toplama', '004'],
  ] as const) {
    await user.click(screen.getByRole('button', { name: title }))
    await screen.findByRole('region', { name: `TKF-2026-${number} — revizyon zinciri` })
    expect(screen.queryByRole('button', { name: /bağlantı/i })).not.toBeInTheDocument()
  }
})

test('AC-1: Finance sees that a link is active but cannot change it', async () => {
  sentQuote({ approvalLink: activeLink })
  signedInAs('Finance')
  renderApp('/teklifler?teklif=q-1')

  expect(
    await screen.findByRole('region', { name: 'Müşteri onay bağlantısı etkin' }),
  ).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: /bağlantı/i })).not.toBeInTheDocument()
})

test('AC-1/S-1: a failed re-read after the link is made does not take the only copy away', async () => {
  sentQuote()
  signedInAs('Sales')
  const { user } = renderApp('/teklifler?teklif=q-1')
  const create = await screen.findByRole('button', { name: 'Onay bağlantısı oluştur' })
  let failed = 0
  const fail = () => {
    failed += 1
    return HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 })
  }
  server.use(http.get('*/api/quotes', fail), http.get('*/api/quotes/:id', fail))

  await user.click(create)
  await waitFor(() => expect(failed).toBeGreaterThanOrEqual(2))
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)))
  expect(screen.getByRole('textbox', { name: 'Müşteri bağlantısı' })).toHaveValue(
    `${window.location.origin}/onay#anahtar-1`,
  )
})

test('AC-1: a quote that is no longer theirs says so', async () => {
  sentQuote()
  signedInAs('Sales')
  const { user } = renderApp('/teklifler?teklif=q-1')
  const create = await screen.findByRole('button', { name: 'Onay bağlantısı oluştur' })
  sentQuote({ responsibleUserId: 'u-5' })

  await user.click(create)
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Teklif bulunamadı; bu arada başkasına devredilmiş olabilir. Listeyi yenileyin.',
  )
})

test('AC-1: after a failed attempt the focus is still on the button', async () => {
  sentQuote()
  let answer: (() => void) | undefined
  let calls = 0
  server.use(
    http.post('*/api/quotes/:id/approval-link', async () => {
      calls += 1
      await new Promise<void>((resolve) => (answer = resolve))
      return HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 })
    }),
  )
  signedInAs('Sales')
  const { user } = renderApp('/teklifler?teklif=q-1')
  const create = await screen.findByRole('button', { name: 'Onay bağlantısı oluştur' })

  await user.click(create)
  await waitFor(() => expect(calls).toBe(1))
  expect(create).toBeEnabled()
  expect(create).toHaveAttribute('aria-disabled', 'true')
  await user.click(create)
  act(() => answer?.())

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Bağlantı oluşturulamadı. Tekrar deneyin.',
  )
  expect(calls).toBe(1)
  expect(create).toHaveFocus()
})

test('AC-1: a refusal is shown with the server’s own reason', async () => {
  sentQuote()
  server.use(
    http.post('*/api/quotes/:id/approval-link', () =>
      HttpResponse.json(
        { status: 409, code: 'quote_expired', detail: 'Teklifin süresi geçti.', traceId: TRACE_ID },
        { status: 409 },
      ),
    ),
  )
  signedInAs('Sales')
  const { user } = renderApp('/teklifler?teklif=q-1')

  await user.click(await screen.findByRole('button', { name: 'Onay bağlantısı oluştur' }))
  expect(await screen.findByRole('alert')).toHaveTextContent('Teklifin süresi geçti.')
})
