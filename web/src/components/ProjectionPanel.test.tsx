import { screen, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import type { ProjectionSummary } from '../api/types'
import { TRACE_ID, emptyProjection } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

const answer = (projection: ProjectionSummary) =>
  server.use(http.get('*/api/scorecard/projection', () => HttpResponse.json(projection)))

const cells = (row: HTMLElement | undefined) =>
  Array.from(row?.querySelectorAll('th, td') ?? [], (cell) => cell.textContent)

test('spec 0008 AC-5/S-8: twelve months with two decimals, their totals and what stays outside', async () => {
  answer({
    months: [
      {
        period: '2027-01',
        income: '50000.00',
        expense: '99500.50',
        oneTimeExpense: '15000.00',
        net: '-49500.50',
        cumulativeNet: '-49500.50',
      },
      {
        period: '2027-02',
        oneTimeExpense: '0.00',
        income: '100000.00',
        expense: '84500.50',
        net: '15499.50',
        cumulativeNet: '-34001.00',
      },
      ...emptyProjection.months.slice(2),
    ],
    totalIncome: '150000.00',
    totalExpense: '184001.00',
    totalNet: '-34001.00',
    beyond: { amount: '75000.00', firstMonth: '2028-01', lastMonth: '2028-05' },
    overdue: '12500.00',
    overdueCount: 3,
  })
  signedInAs('Viewer')
  renderApp('/')

  const table = await screen.findByRole('table', {
    name: '12 AYLIK PROJEKSİYON — OCAK 2027 – ARALIK 2027',
  })
  const rows = within(table).getAllByRole('row')
  expect(rows).toHaveLength(14)
  expect(rows[0]).toHaveTextContent('AyBeklenen gelirGiderNetBirikimli net')
  expect(cells(rows[1])).toEqual([
    'Ocak 2027',
    '₺50.000,00',
    '₺99.500,50tek seferlik ₺15.000 dahil',
    '−₺49.500,50',
    '−₺49.500,50',
  ])
  expect(cells(rows[2])).toEqual([
    'Şubat 2027',
    '₺100.000,00',
    '₺84.500,50',
    '₺15.499,50',
    '−₺34.001,00',
  ])
  expect(rows[12]).toHaveTextContent('Aralık 2027')
  expect(cells(rows[13])).toEqual([
    '12 ay toplamı',
    '₺150.000,00',
    '₺184.001,00',
    '−₺34.001,00',
    '',
  ])
  expect(screen.getByText('12 AYDAN SONRAKİ BEKLEYEN')).toBeInTheDocument()
  expect(screen.getByText('₺75.000,00')).toBeInTheDocument()
  expect(screen.getByText('Bitişli işlerin Ocak – Mayıs 2028 satırları')).toBeInTheDocument()
  expect(screen.getByText('₺12.500,00')).toBeInTheDocument()
  expect(
    screen.getByText('3 kalem; geciken ve bu ayın satırları tabloya girmez'),
  ).toBeInTheDocument()
})

test.each([
  ['2028-02', '2028-02', 'Bitişli işlerin Şubat 2028 satırları'],
  ['2028-11', '2029-01', 'Bitişli işlerin Kasım 2028 – Ocak 2029 satırları'],
])('S-8: the months after the table, %s to %s', async (firstMonth, lastMonth, text) => {
  answer({ ...emptyProjection, beyond: { amount: '1.00', firstMonth, lastMonth } })
  signedInAs('Owner')
  renderApp('/')

  expect(await screen.findByText(text)).toBeInTheDocument()
})

test('S-8: with nothing planned the table stands with zeros and says so', async () => {
  signedInAs('Owner')
  renderApp('/')

  const table = await screen.findByRole('table')
  expect(within(table).getAllByRole('row')).toHaveLength(14)
  expect(screen.getByText('12 aydan sonra bekleyen satır yok')).toBeInTheDocument()
  expect(
    screen.getByText('Geciken satır yok; bu ayın satırları da tabloya girmez'),
  ).toBeInTheDocument()
})

test('a failed projection leaves the scorecard readable and can be asked again', async () => {
  let fail = true
  server.use(
    http.get('*/api/scorecard/projection', () =>
      fail
        ? HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 })
        : HttpResponse.json(emptyProjection),
    ),
  )
  signedInAs('Owner')
  const { user } = renderApp('/')

  expect(await screen.findByRole('alert')).toHaveTextContent('Projeksiyon şu an yüklenemedi')
  expect(screen.getByText('— → ₺0')).toBeInTheDocument()

  fail = false
  await user.click(screen.getByRole('button', { name: 'Projeksiyonu yeniden yükle' }))
  expect(await screen.findByRole('table')).toBeInTheDocument()
  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
})

test('coming back to the scorecard never shows the projection of the last visit', async () => {
  let visits = 0
  let answerAgain = () => {}
  const held = new Promise<void>((resolve) => {
    answerAgain = resolve
  })
  server.use(
    http.get('*/api/scorecard/projection', async () => {
      visits += 1
      if (visits === 1) return HttpResponse.json({ ...emptyProjection, overdue: '111.00' })
      await held
      return HttpResponse.json({ ...emptyProjection, overdue: '222.00' })
    }),
  )
  signedInAs('Owner')
  const { user } = renderApp('/')
  expect(await screen.findByText('₺111,00')).toBeInTheDocument()

  await user.click(screen.getByRole('link', { name: 'Giderler' }))
  await screen.findByRole('table', { name: 'Aralık 2026 giderleri' })
  await user.click(screen.getByRole('link', { name: 'Karne' }))

  expect(await screen.findByText('Projeksiyon yükleniyor…')).toBeInTheDocument()
  expect(screen.queryByText('₺111,00')).not.toBeInTheDocument()
  answerAgain()
  expect(await screen.findByText('₺222,00')).toBeInTheDocument()
})
