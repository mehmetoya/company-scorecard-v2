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
  expect(within(alert).getByText('Karne şu an yüklenemedi')).toBeInTheDocument()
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
  expect(within(alert).getByText('Sunucuya ulaşılamadı')).toBeInTheDocument()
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
  await router.navigate('/hedefler') // Owner: permitted, not built → back to the scorecard, which refetches

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Oturumunuzun süresi doldu, tekrar giriş yapın.',
  )
  expect(router.state.location.pathname).toBe('/giris')
})
