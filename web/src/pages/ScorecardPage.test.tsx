import { screen, within } from '@testing-library/react'
import { HttpResponse, delay, http } from 'msw'
import { TRACE_ID, emptyScorecard } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

test('AC-3/S-4: the empty scorecard shows its quarter, — → ₺0, three ₺0 cards and empty states', async () => {
  signedInAs('Owner')
  renderApp('/')

  expect(await screen.findByText('Karne — 2026 Q4')).toBeInTheDocument()
  expect(screen.getByText('Q4 HEDEFİ → GERÇEKLEŞEN')).toBeInTheDocument()
  expect(screen.getByText('— → ₺0')).toBeInTheDocument()
  expect(screen.getByText('Hedef henüz girilmedi')).toBeInTheDocument()
  expect(screen.getAllByText('₺0')).toHaveLength(3)
  expect(screen.getByText('Açık teklif yok')).toBeInTheDocument()
  expect(screen.getByText('gelir ₺0 · gider ₺0')).toBeInTheDocument()
  expect(screen.getByText('Henüz veri yok')).toBeInTheDocument()
  expect(screen.getByText('Geciken tahsilat yok.')).toBeInTheDocument()
  expect(screen.getByRole('heading', { name: 'GİDER DAĞILIMI — ARALIK' })).toBeInTheDocument()
  expect(screen.getByText('Bu ay gider girilmedi.')).toBeInTheDocument()
  expect(screen.getByText('Tüm tutarlar KDV hariç · Boreas Mühendislik A.Ş.')).toBeInTheDocument()
})

test('AC-3: values come from the API, not from the page', async () => {
  server.use(
    http.get('*/api/scorecard', () =>
      HttpResponse.json({
        ...emptyScorecard,
        quarterLabel: '2027 Q1',
        month: '2027-01',
        openPipeline: '1250000.50',
        openQuoteCount: 3,
      }),
    ),
  )
  signedInAs('Owner')
  renderApp('/')

  expect(await screen.findByText('Karne — 2027 Q1')).toBeInTheDocument()
  expect(screen.getByText('₺1.250.000,50')).toBeInTheDocument()
  expect(screen.getByText('3 açık teklif')).toBeInTheDocument()
  expect(screen.getByRole('heading', { name: 'GİDER DAĞILIMI — OCAK' })).toBeInTheDocument()
})

test('0004 AC-3/S-5: a viewer reads the open pipeline total and count', async () => {
  server.use(
    http.get('*/api/scorecard', () =>
      HttpResponse.json({ ...emptyScorecard, openPipeline: '1855000.00', openQuoteCount: 4 }),
    ),
  )
  signedInAs('Viewer')
  renderApp('/')

  const card = (await screen.findByText('AÇIK TEKLİF HATTI')).parentElement
  expect(within(card as HTMLElement).getByText('₺1.855.000')).toBeInTheDocument()
  expect(within(card as HTMLElement).getByText('4 açık teklif')).toBeInTheDocument()
})

test('AC-4/S-5: loading is announced while the scorecard is on its way', async () => {
  server.use(
    http.get('*/api/scorecard', async () => {
      await delay(50)
      return HttpResponse.json(emptyScorecard)
    }),
  )
  signedInAs('Owner')
  renderApp('/')

  expect(await screen.findByText('Karne yükleniyor…')).toHaveAttribute('role', 'status')
  expect(await screen.findByText('— → ₺0')).toBeInTheDocument()
})

test('AC-4/S-6: a failure shows the full traceId and Tekrar dene recovers', async () => {
  let fail = true
  server.use(
    http.get('*/api/scorecard', () =>
      fail
        ? HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 })
        : HttpResponse.json(emptyScorecard),
    ),
  )
  signedInAs('Owner')
  const { user } = renderApp('/')

  const alert = await screen.findByRole('alert')
  expect(
    within(alert).getByRole('heading', { level: 2, name: 'Karne şu an yüklenemedi' }),
  ).toBeInTheDocument()
  expect(within(alert).getByText(TRACE_ID)).toBeInTheDocument()

  fail = false
  await user.click(within(alert).getByRole('button', { name: 'Tekrar dene' }))

  expect(await screen.findByText('— → ₺0')).toBeInTheDocument()
  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
})

test.each([
  ['an empty 502 from a proxy', () => new HttpResponse(null, { status: 502 })],
  ['a network error', () => HttpResponse.error()],
])('spec 0011 AC-1/S-1: %s says the server was not reached, without a code', async (_, answer) => {
  let down = true
  server.use(
    http.get('*/api/scorecard', () => (down ? answer() : HttpResponse.json(emptyScorecard))),
  )
  signedInAs('Owner')
  const { user } = renderApp('/')

  const alert = await screen.findByRole('alert')
  expect(
    within(alert).getByRole('heading', { level: 2, name: 'Sunucuya ulaşılamadı' }),
  ).toBeInTheDocument()
  expect(alert).toHaveTextContent('İnternet bağlantınızı kontrol edip tekrar deneyin.')
  expect(alert).not.toHaveTextContent(/kod/i)
  expect(alert.querySelector('code')).toBeNull()
  expect(within(alert).queryByText('Karne şu an yüklenemedi')).not.toBeInTheDocument()

  down = false
  await user.click(within(alert).getByRole('button', { name: 'Tekrar dene' }))
  expect(await screen.findByText('— → ₺0')).toBeInTheDocument()
})

test('AC-7/S-3: a session that cannot be renewed returns to sign-in with the expiry message', async () => {
  signedInAs('Owner')
  const { router } = renderApp('/')
  await screen.findByText('— → ₺0')

  server.use(
    http.get('*/api/scorecard', () => HttpResponse.json({ status: 401 }, { status: 401 })),
    http.post('*/api/auth/refresh', () =>
      HttpResponse.json({ status: 401, code: 'session_expired' }, { status: 401 }),
    ),
  )
  await router.navigate('/yok-boyle-bir-yer') // unknown address → back to the scorecard, which refetches

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Oturumunuzun süresi doldu, tekrar giriş yapın.',
  )
  expect(router.state.location.pathname).toBe('/giris')
})

const targetSeries = {
  ...emptyScorecard,
  quarterTarget: '500000.00',
  quarterActual: '414000.50',
  quarterPercent: 83,
  lastSixMonths: [
    { period: '2026-11', target: '170000.00', actual: '180000.00' },
    { period: '2026-12', target: null, actual: '99000.50' },
  ],
}

test('spec 0007 AC-8/S-6: the quarter target, its percent and the target series', async () => {
  server.use(http.get('*/api/scorecard', () => HttpResponse.json(targetSeries)))
  signedInAs('Viewer')
  const { container } = renderApp('/')

  expect(await screen.findByText('₺500.000 → ₺414.000,50')).toBeInTheDocument()
  expect(screen.getByText('%83 gerçekleşti')).toBeInTheDocument()
  expect(container.querySelector('.progress-fill')).toHaveStyle({ width: '83%' })
  expect(screen.getByRole('row', { name: 'Kasım ₺170.000 ₺180.000' })).toBeInTheDocument()
  expect(screen.getByRole('row', { name: 'Aralık — ₺99.000,50' })).toBeInTheDocument()
})

test('spec 0007 AC-8: the percent may pass 100, the bar stops there', async () => {
  server.use(
    http.get('*/api/scorecard', () => HttpResponse.json({ ...targetSeries, quarterPercent: 140 })),
  )
  signedInAs('Owner')
  const { container } = renderApp('/')

  expect(await screen.findByText('%140 gerçekleşti')).toBeInTheDocument()
  expect(container.querySelector('.progress-fill')).toHaveStyle({ width: '100%' })
})

test.each([
  ['zero', '0.00', '₺0 → ₺100'],
  ['missing', null, '— → ₺100'],
])('spec 0007 AC-8: a %s target has no percent', async (_, quarterTarget, value) => {
  server.use(
    http.get('*/api/scorecard', () =>
      HttpResponse.json({ ...emptyScorecard, quarterTarget, quarterActual: '100.00' }),
    ),
  )
  signedInAs('Owner')
  renderApp('/')

  expect(await screen.findByText(value)).toBeInTheDocument()
  expect(screen.getByText('Gerçekleşme: —')).toBeInTheDocument()
  expect(screen.queryByText(/gerçekleşti/)).not.toBeInTheDocument()
})

test('0006 AC-3, AC-4/S-8: actuals and overdue lines, each with its planned month and days', async () => {
  const item = (jobTitle: string, period: string, amount: string, daysOverdue: number) => ({
    jobTitle,
    period,
    amount,
    daysOverdue,
  })
  server.use(
    http.get('*/api/scorecard', () =>
      HttpResponse.json({
        ...emptyScorecard,
        quarterActual: '414000.50',
        monthIncome: '99000.50',
        monthNet: '99000.50',
        overdue: '66000.00',
        overdueCount: 3,
        lastSixMonths: emptyScorecard.lastSixMonths.map((m) =>
          m.period === '2026-12' ? { ...m, actual: '99000.50' } : m,
        ),
        overdueItems: [
          item('Barkod Entegrasyonu', '2026-10', '60000.00', 55),
          // A split and undone line leaves two rows of one job and month.
          item('Saha Veri Toplama', '2026-11', '3000.00', 25),
          item('Saha Veri Toplama', '2026-11', '3000.00', 25),
        ],
      }),
    ),
  )
  signedInAs('Viewer')
  renderApp('/')

  expect(await screen.findByText('— → ₺414.000,50')).toBeInTheDocument()
  expect(screen.getByText('gelir ₺99.000,50 · gider ₺0')).toBeInTheDocument()
  expect(screen.getByText('3 kalem')).toBeInTheDocument()
  expect(screen.getByRole('row', { name: 'Aralık — ₺99.000,50' })).toBeInTheDocument()
  const overdue = within(screen.getByRole('region', { name: 'GECİKEN TAHSİLATLAR' }))
  expect(overdue.getAllByRole('listitem').map((li) => li.textContent)).toEqual([
    'Barkod EntegrasyonuEkim 2026 · 55 gün₺60.000',
    'Saha Veri ToplamaKasım 2026 · 25 gün₺3.000',
    'Saha Veri ToplamaKasım 2026 · 25 gün₺3.000',
  ])
})

test('0004 AC-3: coming back to the scorecard never shows the total of the last visit', async () => {
  // The second answer waits until the test lets it go, so an old total on screen would be seen.
  let visits = 0
  let answer = () => {}
  const held = new Promise<void>((resolve) => {
    answer = resolve
  })
  server.use(
    http.get('*/api/scorecard', async () => {
      visits += 1
      if (visits === 1)
        return HttpResponse.json({
          ...emptyScorecard,
          openPipeline: '1855000.00',
          openQuoteCount: 4,
        })
      await held
      return HttpResponse.json({ ...emptyScorecard, openPipeline: '395000.00', openQuoteCount: 1 })
    }),
  )
  signedInAs('Owner')
  const { user } = renderApp('/')
  expect(await screen.findByText('₺1.855.000')).toBeInTheDocument()

  await user.click(screen.getByRole('link', { name: 'Teklif Hattı' }))
  await screen.findByRole('table', { name: 'Teklifler' })
  await user.click(screen.getByRole('link', { name: 'Karne' }))

  expect(await screen.findByText('Karne yükleniyor…')).toBeInTheDocument()
  expect(screen.queryByText('₺1.855.000')).not.toBeInTheDocument()
  answer()
  expect(await screen.findByText('₺395.000')).toBeInTheDocument()
  expect(screen.getByText('1 açık teklif')).toBeInTheDocument()
})

test('spec 0008 AC-4/S-7: the breakdown closes with the month total; the net may be negative', async () => {
  server.use(
    http.get('*/api/scorecard', () =>
      HttpResponse.json({
        ...emptyScorecard,
        monthExpense: '106000.50',
        monthNet: '-6000.50',
        expenseBreakdown: [
          { category: 'Personel', amount: '62000.00' },
          { category: 'Yazılım', amount: '44000.50' },
        ],
      }),
    ),
  )
  signedInAs('Viewer')
  renderApp('/')

  const breakdown = within(await screen.findByRole('region', { name: 'GİDER DAĞILIMI — ARALIK' }))
  expect(breakdown.getAllByRole('listitem').map((row) => row.textContent)).toEqual([
    'Personel₺62.000',
    'Yazılım₺44.000,50',
    'Toplam₺106.000,50',
  ])
  expect(screen.getByText('−₺6.000,50')).toBeInTheDocument()
})
