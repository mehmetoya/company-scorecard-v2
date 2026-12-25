import { onlineManager } from '@tanstack/react-query'
import { act, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import type { QuoteDetail } from '../api/types'
import { TRACE_ID, backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

const rowOf = (title: string) => {
  const row = screen.getByRole('button', { name: title }).closest('tr')
  if (!row) throw new Error(`no row for ${title}`)
  return within(row)
}

test('AC-5/S-1: the header counts only open quotes; each row shows number, revision, amount, status text and age', async () => {
  signedInAs('Owner')
  renderApp('/teklifler')

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Açık teklifler — 3 teklif, ₺1.855.000' }),
  ).toBeInTheDocument()
  expect(
    screen.getByText(
      'Tutarlar geçerli revizyonun tutarıdır, KDV hariç. Yaş: ilk gönderimden bu yana gün.',
    ),
  ).toBeInTheDocument()

  const table = screen.getByRole('table', { name: 'Teklifler' })
  expect(
    within(table)
      .getAllByRole('columnheader')
      .map((h) => h.textContent),
  ).toEqual(['Teklif', 'Müşteri', 'Sorumlu', 'Tutar', 'Durum', 'Yaş'])
  expect(within(table).getAllByRole('row')).toHaveLength(5)

  const depo = rowOf('Depo Otomasyon')
  expect(depo.getByText('TKF-2026-001 · R1')).toBeInTheDocument()
  expect(depo.getByText('₺395.000')).toBeInTheDocument()
  expect(depo.getByText('REVİZYONDA')).toBeInTheDocument()
  expect(depo.getByText('38 g')).toBeInTheDocument()
  expect(depo.getByText('Aslı Demir')).toBeInTheDocument()

  // AC-5: an expired quote is flagged in words; its status does not change.
  const hat = rowOf('Hat Modernizasyonu')
  expect(hat.getByText('GÖNDERİLDİ')).toBeInTheDocument()
  expect(hat.getByText('Süresi geçti')).toBeInTheDocument()

  // A closed quote has no age; a lost one shows its reason.
  const enerji = rowOf('Enerji İzleme')
  expect(enerji.getByText('KAYBEDİLDİ')).toBeInTheDocument()
  expect(enerji.getByText('Neden: Fiyat')).toBeInTheDocument()
  expect(enerji.getByText('—')).toBeInTheDocument()

  expect(rowOf('Saha Veri Toplama').getByText('TASLAK')).toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'Yeni teklif' })).toHaveAttribute(
    'href',
    '/teklifler/yeni',
  )
})

test('AC-5/S-1: selecting a quote shows its whole revision chain beside the list', async () => {
  signedInAs('Owner')
  const { user, router } = renderApp('/teklifler')

  await user.click(await screen.findByRole('button', { name: 'Depo Otomasyon' }))

  const panel = await screen.findByRole('region', { name: 'TKF-2026-001 — revizyon zinciri' })
  expect(router.state.location.search).toBe('?teklif=q-1')
  expect(screen.getByRole('button', { name: 'Depo Otomasyon' })).toHaveAttribute(
    'aria-pressed',
    'true',
  )
  const items = within(panel).getAllByRole('listitem')
  expect(items).toHaveLength(2)
  expect(items[0]).toHaveTextContent('R0₺450.000Konveyör ve WMS12.11.2026 · gönderildi')
  expect(items[1]).toHaveTextContent('R1₺395.000 · geçerliİndirimli18.12.2026 · gönderilmedi')
  expect(
    within(panel).getByText(
      'Depo Otomasyon · Vega Lojistik · sorumlu Aslı Demir · geçerlilik 15.01.2027',
    ),
  ).toBeInTheDocument()
  expect(within(panel).getByRole('button', { name: 'Gönder' })).toBeInTheDocument()
  expect(within(panel).getByRole('link', { name: 'Revizyonu düzenle' })).toHaveAttribute(
    'href',
    '/teklifler/q-1/revizyon',
  )
  expect(within(panel).getByRole('button', { name: 'Sonuçlandır' })).toBeInTheDocument()
  expect(
    within(panel).getByText(
      'Eski sürümler silinmez ve değişmez. Kazanılırsa geçerli sürümün tutarı kazanılan tutar olur.',
    ),
  ).toBeInTheDocument()
})

test('AC-5: a sent quote offers Revizyon ekle; a closed one offers nothing', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler')

  await user.click(await screen.findByRole('button', { name: 'Hat Modernizasyonu' }))
  const sent = await screen.findByRole('region', { name: 'TKF-2026-002 — revizyon zinciri' })
  expect(within(sent).getByRole('link', { name: 'Revizyon ekle' })).toHaveAttribute(
    'href',
    '/teklifler/q-2/revizyon',
  )
  expect(within(sent).queryByRole('button', { name: 'Gönder' })).not.toBeInTheDocument()

  await user.click(screen.getByRole('button', { name: 'Enerji İzleme' }))
  const closed = await screen.findByRole('region', { name: 'TKF-2026-003 — revizyon zinciri' })
  expect(within(closed).queryByRole('button', { name: 'Sonuçlandır' })).not.toBeInTheDocument()
  expect(within(closed).queryByRole('link', { name: 'Revizyon ekle' })).not.toBeInTheDocument()
})

test('AC-5: sending a draft moves it to GÖNDERİLDİ in the list', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler?teklif=q-4')

  const panel = await screen.findByRole('region', { name: 'TKF-2026-004 — revizyon zinciri' })
  await user.click(within(panel).getByRole('button', { name: 'Gönder' }))

  await waitFor(() => {
    expect(rowOf('Saha Veri Toplama').getByText('GÖNDERİLDİ')).toBeInTheDocument()
  })
  expect(rowOf('Saha Veri Toplama').getByText('0 g')).toBeInTheDocument()
})

test('AC-5: the status filter, the responsible filter and the Turkish search go to the server', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler')

  await screen.findByRole('table', { name: 'Teklifler' })
  await user.selectOptions(screen.getByLabelText('Durum'), 'Kapanmış')
  await waitFor(() => {
    expect(screen.queryByRole('button', { name: 'Depo Otomasyon' })).not.toBeInTheDocument()
  })
  expect(screen.getByRole('button', { name: 'Enerji İzleme' })).toBeInTheDocument()
  expect(backend.calls).toContain('quotes?status=closed')
  // The header keeps counting every open quote, whatever the filters.
  expect(
    screen.getByRole('heading', { level: 1, name: 'Açık teklifler — 3 teklif, ₺1.855.000' }),
  ).toBeInTheDocument()

  await user.selectOptions(screen.getByLabelText('Durum'), 'Tümü')
  await user.selectOptions(screen.getByLabelText('Sorumlu'), 'Selim Boreas')
  await waitFor(() => {
    expect(screen.getAllByRole('row')).toHaveLength(2)
  })
  expect(screen.getByRole('button', { name: 'Hat Modernizasyonu' })).toBeInTheDocument()

  await user.selectOptions(screen.getByLabelText('Sorumlu'), 'Tümü')
  await user.type(screen.getByRole('searchbox', { name: 'Ara' }), 'İZLEME')
  await waitFor(() => {
    expect(screen.getAllByRole('row')).toHaveLength(2)
  })
  expect(screen.getByRole('button', { name: 'Enerji İzleme' })).toBeInTheDocument()
  expect(backend.calls).toContain(`quotes?q=${encodeURIComponent('İZLEME')}`)
  expect(screen.getByRole('searchbox', { name: 'Ara' })).toHaveAttribute(
    'placeholder',
    'Teklif no, başlık, müşteri',
  )
})

test('AC-5/S-2: with no quotes the page says so and offers the first one', async () => {
  backend.quotes = []
  signedInAs('Sales')
  renderApp('/teklifler')

  expect(await screen.findByRole('heading', { name: 'Henüz teklifiniz yok' })).toBeInTheDocument()
  expect(
    screen.getByText(
      'İlk teklifinizi açtığınızda burada durumu ve yaşıyla görünür. Müşteriyi teklif formundan da ekleyebilirsiniz.',
    ),
  ).toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'Yeni teklif' })).toBeInTheDocument()
  expect(screen.queryByRole('table')).not.toBeInTheDocument()
})

test('AC-5/S-8: a failure shows the support code and Tekrar dene recovers', async () => {
  let fail = true
  server.use(
    http.get('*/api/quotes', ({ request }) => {
      if (!fail) return undefined
      return request.headers.get('Authorization')
        ? HttpResponse.json({ status: 500, code: 'unexpected', traceId: TRACE_ID }, { status: 500 })
        : undefined
    }),
  )
  signedInAs('Owner')
  const { user } = renderApp('/teklifler')

  const alert = await screen.findByRole('alert')
  expect(within(alert).getByRole('heading', { name: 'Teklifler yüklenemedi' })).toBeInTheDocument()
  expect(
    within(alert).getByText(
      'Bir sorun oluştu. Biraz sonra tekrar deneyin; sürerse destek koduyla bize ulaşın.',
    ),
  ).toBeInTheDocument()
  expect(within(alert).getByText(TRACE_ID)).toBeInTheDocument()

  fail = false
  await user.click(within(alert).getByRole('button', { name: 'Tekrar dene' }))
  expect(await screen.findByRole('table', { name: 'Teklifler' })).toBeInTheDocument()
})

test('AC-7/S-7: finance reads the pipeline and chains but sees no way to change them', async () => {
  signedInAs('Finance')
  const { user } = renderApp('/teklifler')

  await user.click(await screen.findByRole('button', { name: 'Depo Otomasyon' }))
  const panel = await screen.findByRole('region', { name: 'TKF-2026-001 — revizyon zinciri' })
  expect(within(panel).getAllByRole('listitem')).toHaveLength(2)
  expect(screen.queryByRole('link', { name: 'Yeni teklif' })).not.toBeInTheDocument()
  expect(within(panel).queryByRole('button', { name: 'Sonuçlandır' })).not.toBeInTheDocument()
  expect(within(panel).queryByRole('button', { name: 'Gönder' })).not.toBeInTheDocument()
  expect(within(panel).queryByRole('link', { name: /Revizyon/ })).not.toBeInTheDocument()
  expect(screen.getByRole('columnheader', { name: 'Sorumlu' })).toBeInTheDocument()
})

test('AC-7: sales sees only its own quotes and no Sorumlu column or filter', async () => {
  signedInAs('Sales')
  renderApp('/teklifler')

  await screen.findByRole('table', { name: 'Teklifler' })
  expect(screen.queryByRole('button', { name: 'Hat Modernizasyonu' })).not.toBeInTheDocument()
  expect(screen.getAllByRole('row')).toHaveLength(4)
  expect(screen.queryByRole('columnheader', { name: 'Sorumlu' })).not.toBeInTheDocument()
  expect(screen.queryByLabelText('Sorumlu')).not.toBeInTheDocument()
  expect(
    screen.getByRole('heading', { level: 1, name: 'Açık teklifler — 2 teklif, ₺605.000' }),
  ).toBeInTheDocument()
})

test('AC-7: a viewer may not open the pipeline', async () => {
  signedInAs('Viewer')
  renderApp('/teklifler')

  expect(
    await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
  ).toBeInTheDocument()
  expect(backend.calls.some((c) => c.startsWith('quotes'))).toBe(false)
})

test('R-5: the pipeline is read again on every visit, never served from a cache', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler')

  await screen.findByRole('table', { name: 'Teklifler' })
  const first = backend.quotes[0]
  if (first) first.title = 'Depo Otomasyon (güncel)'
  await user.click(screen.getByRole('link', { name: 'Karne' }))
  // ByText, not ByRole: the role query over the whole scorecard is slow enough to time out.
  await screen.findByText('Çeyreğin durumu', { selector: 'h1' })
  await user.click(screen.getByRole('link', { name: 'Teklif Hattı' }))

  expect(await screen.findByRole('button', { name: 'Depo Otomasyon (güncel)' })).toBeInTheDocument()
  expect(backend.calls.filter((c) => c === 'quotes')).toHaveLength(2)
})

test('spec 0011 AC-1: an answer without a body says the server was not reached, without a code', async () => {
  server.use(http.get('*/api/quotes', () => new HttpResponse(null, { status: 502 })))
  signedInAs('Owner')
  renderApp('/teklifler')

  const alert = await screen.findByRole('alert')
  expect(within(alert).getByRole('heading', { name: 'Sunucuya ulaşılamadı' })).toBeInTheDocument()
  expect(alert).not.toHaveTextContent(/kod/i)
  expect(within(alert).getByRole('button', { name: 'Tekrar dene' })).toBeInTheDocument()
})

// Spec 0004: win rate, loss reasons and who may hand a quote over.
const closed = (id: string, status: 'Won' | 'Lost' | 'Abandoned', sent = true): QuoteDetail => ({
  id,
  number: `TKF-2026-${id}`,
  title: `Kapanan ${id}`,
  customerId: 'c-1',
  customerTitle: 'Vega Lojistik',
  responsibleUserId: 'u-1',
  responsibleName: 'Selim Boreas',
  status,
  lossReason: status === 'Lost' ? 'Timing' : null,
  wonAmount: status === 'Won' ? '100000.00' : null,
  ageDays: null,
  expired: false,
  version: 1,
  revisions: [
    {
      number: 0,
      amount: '100000.00',
      validUntil: '2026-12-31',
      scopeNote: null,
      createdAt: '2026-11-01T08:00:00Z',
      sentAt: sent ? '2026-11-02T08:00:00Z' : null,
    },
  ],
})

test('0004 AC-1, AC-2/S-1: the win rate, its counts and every loss reason stand beside the summary', async () => {
  // With the sample's quote lost on price: 3 won, 2 lost, 1 abandoned after sending; a draft left out.
  backend.quotes.push(
    closed('101', 'Won'),
    closed('102', 'Won'),
    closed('103', 'Won'),
    closed('104', 'Lost'),
    closed('105', 'Abandoned'),
    closed('106', 'Abandoned', false),
  )
  signedInAs('Owner')
  renderApp('/teklifler')

  const rate = within(await screen.findByRole('region', { name: 'KAZANMA ORANI — SON 12 AY' }))
  expect(rate.getByText('%50')).toBeInTheDocument()
  expect(rate.getByText('3 / 6')).toBeInTheDocument()
  const reasons = within(screen.getByRole('region', { name: 'KAYIP NEDENLERİ — SON 12 AY' }))
  expect(reasons.getAllByRole('term').map((term) => term.textContent)).toEqual([
    'Fiyat',
    'Rakip',
    'Zamanlama',
    'Diğer',
  ])
  expect(reasons.getAllByRole('definition').map((count) => count.textContent)).toEqual([
    '1',
    '0',
    '1',
    '0',
  ])
  expect(
    reasons.getByText('Kaybedilen 2 teklif. Ayrıca gönderildikten sonra vazgeçilen 1 teklif var.'),
  ).toBeInTheDocument()
})

test('0004 AC-1/S-2: with nothing decided the rate is — and no reason is listed', async () => {
  backend.quotes = backend.quotes.filter((q) => q.status !== 'Lost')
  signedInAs('Owner')
  renderApp('/teklifler')

  const rate = within(await screen.findByRole('region', { name: 'KAZANMA ORANI — SON 12 AY' }))
  expect(rate.getByText('—')).toBeInTheDocument()
  expect(rate.getByText('0 / 0')).toBeInTheDocument()
  expect(
    rate.getByText(
      'Son 12 ayda sonuçlanan teklif yok. İlk teklif sonuçlanınca oran burada görünür.',
    ),
  ).toBeInTheDocument()
  const reasons = within(screen.getByRole('region', { name: 'KAYIP NEDENLERİ — SON 12 AY' }))
  expect(reasons.getByText('Kaybedilen teklif yok.')).toBeInTheDocument()
  expect(reasons.queryAllByRole('term')).toHaveLength(0)
})

test('0004 AC-4: only the owner is offered Sorumluyu değiştir, and only on an open quote', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler?teklif=q-1')
  const open = await screen.findByRole('region', { name: 'TKF-2026-001 — revizyon zinciri' })
  expect(within(open).getByRole('button', { name: 'Sorumluyu değiştir' })).toBeInTheDocument()

  await user.click(screen.getByRole('button', { name: 'Enerji İzleme' }))
  await screen.findByRole('region', { name: 'TKF-2026-003 — revizyon zinciri' })
  expect(screen.queryByRole('button', { name: 'Sorumluyu değiştir' })).not.toBeInTheDocument()
})

test.each(['Sales', 'Finance'] as const)(
  '0004 AC-4: %s does not see Sorumluyu değiştir and never asks for the list',
  async (role) => {
    signedInAs(role)
    renderApp('/teklifler?teklif=q-1')

    await screen.findByRole('region', { name: 'TKF-2026-001 — revizyon zinciri' })
    expect(screen.queryByRole('button', { name: 'Sorumluyu değiştir' })).not.toBeInTheDocument()
    expect(backend.calls).not.toContain('assignees')
  },
)

// Spec 0005, review round 2, L-2: a Sales user whose quote was handed over gets a 404 on the next read.
test('spec 0005 AC-9: a quote that is gone when it is read again leaves the panel, with its buttons', async () => {
  signedInAs('Sales')
  renderApp('/teklifler?teklif=q-1')
  const panel = await screen.findByRole('region', { name: 'TKF-2026-001 — revizyon zinciri' })
  expect(within(panel).getByRole('button', { name: 'Sonuçlandır' })).toBeInTheDocument()
  server.use(
    http.get('*/api/quotes/:id', () => HttpResponse.json({ status: 404 }, { status: 404 })),
  )

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))

  expect(await screen.findByText('Teklif bulunamadı.')).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Sonuçlandır' })).not.toBeInTheDocument()
  expect(screen.queryByRole('link', { name: 'Revizyon ekle' })).not.toBeInTheDocument()
})

test('spec 0005 AC-9: a pipeline the server refuses on a later read does not stay on the screen', async () => {
  signedInAs('Owner')
  renderApp('/teklifler')
  await screen.findByRole('table', { name: 'Teklifler' })
  server.use(
    http.get('*/api/quotes', () =>
      HttpResponse.json({ status: 403, traceId: TRACE_ID }, { status: 403 }),
    ),
  )

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))

  expect(await screen.findByRole('alert')).toHaveTextContent(TRACE_ID)
  expect(screen.queryByRole('table', { name: 'Teklifler' })).not.toBeInTheDocument()
  expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(/^Açık teklifler$/)
})
