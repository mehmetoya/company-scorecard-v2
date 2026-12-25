import { screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, delay, http } from 'msw'
import { TRACE_ID, backend, storedTargets, targetYear } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

const year2026 = [
  100000, 100000, 120000, 120000, 120000, 130000, 130000, 110000, 140000, 150000, 170000, 180000,
]

async function open() {
  signedInAs('Owner')
  const app = renderApp('/hedefler')
  await screen.findByRole('table', { name: /aylık tahsilat hedefleri/ })
  return app
}

const row = (name: string) =>
  within(screen.getByRole('table', { name: /aylık tahsilat hedefleri/ })).getByRole('row', {
    name: new RegExp(`^${name}`),
  })
const save = () => screen.getByRole('button', { name: 'Kaydet' })
const sent = () => backend.calls.filter((c) => c.startsWith('targets-save'))

test('AC-1, AC-2/S-1: the year table shows the months, quarter totals and the year total', async () => {
  backend.targets[2026] = storedTargets(year2026)
  await open()

  expect(screen.getByRole('heading', { name: 'Hedefler', level: 1 })).toBeInTheDocument()
  expect(screen.getByLabelText('Mali yıl')).toHaveValue('2026')
  expect(screen.getByLabelText('Ocak')).toHaveValue('100.000')
  expect(screen.getByLabelText('Aralık')).toHaveValue('180.000')
  expect(screen.getByLabelText('Q4 hedefi')).toHaveValue('')
  expect(within(row('Q1')).getByText('₺320.000')).toBeInTheDocument()
  expect(within(row('Q4')).getByText('₺500.000')).toBeInTheDocument()
  expect(within(row('Yıl')).getByText('₺1.570.000')).toBeInTheDocument()
  expect(screen.queryByText(/henüz hedef girilmedi/)).not.toBeInTheDocument()
})

test('AC-1, AC-2/S-2: an empty year says so; totals follow the typing; zero and blank are saved apart', async () => {
  const { user } = await open()
  expect(
    screen.getByText(
      '2026 için henüz hedef girilmedi. Ayları doldurdukça çeyrek ve yıl toplamları kendiliğinden hesaplanır.',
    ),
  ).toBeInTheDocument()
  expect(within(row('Yıl')).getByText('—')).toBeInTheDocument()

  await user.type(screen.getByLabelText('Ocak'), '100.000')
  await user.type(screen.getByLabelText('Şubat'), '50000')
  await user.type(screen.getByLabelText('Mart'), '0')
  await user.type(screen.getByLabelText('Nisan'), '7')

  expect(within(row('Q1')).getByText('₺150.000')).toBeInTheDocument()
  expect(within(row('Yıl')).getByText('₺150.007')).toBeInTheDocument()

  await user.click(save())

  expect(await screen.findByText('Hedefler kaydedildi.')).toHaveAttribute('role', 'status')
  expect(sent()).toEqual([
    `targets-save ${JSON.stringify({
      year: 2026,
      version: null,
      months: ['100000', '50000', '0', '7', ...Array.from({ length: 8 }, () => null)],
      quarters: [null, null, null, null],
    })}`,
  ])
  expect(screen.getByLabelText('Mart')).toHaveValue('0')
  expect(screen.getByLabelText('Mayıs')).toHaveValue('')
  expect(within(row('Yıl')).getByText('₺150.007')).toBeInTheDocument()
})

test('AC-3/S-3: a typed quarter that differs warns with the amount and still saves', async () => {
  backend.targets[2026] = storedTargets(year2026)
  const { user } = await open()
  const quarter = screen.getByLabelText('Q4 hedefi')

  await user.type(quarter, '520.000')
  expect(
    screen.getByText(
      'Q4 hedefi ayların toplamından ₺20.000 fazla. Kaydedebilirsiniz; karne ayların toplamını (₺500.000) kullanır.',
    ),
  ).toBeInTheDocument()
  expect(quarter).toHaveAccessibleDescription('Toplamdan ₺20.000 fazla')
  expect(quarter).not.toHaveAttribute('aria-invalid')

  await user.clear(quarter)
  await user.type(quarter, '499.999')
  expect(quarter).toHaveAccessibleDescription('Toplamdan ₺1 eksik')

  await user.click(save())
  expect(await screen.findByText('Hedefler kaydedildi.')).toBeInTheDocument()
  // The warning now comes from the saved year, no longer from the preview.
  expect(screen.getByText(/^Q4 hedefi ayların toplamından ₺1 eksik\./)).toBeInTheDocument()

  await user.clear(screen.getByLabelText('Q4 hedefi'))
  await user.type(screen.getByLabelText('Q4 hedefi'), '500000')
  expect(screen.queryByText(/ayların toplamından/)).not.toBeInTheDocument()
  expect(screen.getByLabelText('Q4 hedefi')).not.toHaveAttribute('aria-describedby')
})

test('AC-3: a typed quarter without months says the scorecard shows no target', async () => {
  const { user } = await open()

  await user.type(screen.getByLabelText('Q2 hedefi'), '100')

  expect(
    screen.getByText(/^Q2 hedefi .*₺100 fazla\. .*karne hedef göstermez\.$/),
  ).toBeInTheDocument()
})

test('AC-1/S-4: every wrong field is marked and explained; nothing is sent', async () => {
  backend.targets[2026] = storedTargets(year2026)
  const { user } = await open()
  const wrong = [
    ['Şubat', '-1', 'Hedef 0 ya da daha büyük olmalı.'],
    ['Mayıs', '120.000,50', 'Hedef kuruşsuz, tam lira olmalı.'],
    ['Eylül', 'yüz kırk', 'Hedef sayı olmalı.'],
  ] as const
  for (const [label, value] of wrong) {
    await user.clear(screen.getByLabelText(label))
    await user.type(screen.getByLabelText(label), value)
  }

  await user.click(save())

  expect(screen.getByRole('alert')).toHaveTextContent('Hedefler kaydedilmedi: 3 alan düzeltilmeli.')
  for (const [label, value, message] of wrong) {
    expect(screen.getByLabelText(label)).toHaveValue(value)
    expect(screen.getByLabelText(label)).toBeInvalid()
    expect(screen.getByLabelText(label)).toHaveAccessibleDescription(message)
  }
  expect(screen.getByLabelText('Ocak')).toBeValid()
  expect(within(row('Q1')).getByText('—')).toBeInTheDocument()
  expect(within(row('Q4')).getByText('₺500.000')).toBeInTheDocument()
  expect(within(row('Yıl')).getByText('—')).toBeInTheDocument()
  expect(sent()).toEqual([])
})

test('AC-1: a field the API refuses is marked too', async () => {
  server.use(
    http.put('*/api/targets', () =>
      HttpResponse.json(
        { status: 400, errors: { 'months[1]': ['Hedef çok büyük.'] } },
        { status: 400 },
      ),
    ),
  )
  const { user } = await open()

  await user.type(screen.getByLabelText('Şubat'), '5')
  await user.click(save())

  expect(await screen.findByRole('alert')).toHaveTextContent('1 alan düzeltilmeli')
  expect(screen.getByLabelText('Şubat')).toHaveAccessibleDescription('Hedef çok büyük.')
})

test('AC-4/S-5: the history shows who, when, old and new, newest first', async () => {
  const by = 'Selim Boreas'
  backend.targets[2026] = storedTargets(
    [100, null, 120],
    [300],
    [
      {
        at: '2026-12-19T21:32:00Z',
        by,
        period: '2026-03',
        quarter: null,
        before: '100.00',
        after: '120.00',
      },
      {
        at: '2026-01-12T08:05:00Z',
        by: null,
        period: null,
        quarter: 1,
        before: null,
        after: '300.00',
      },
      {
        at: '2026-01-12T08:05:00Z',
        by,
        period: '2026-02',
        quarter: null,
        before: '50.00',
        after: null,
      },
    ],
  )
  const { user } = await open()

  const rows = () =>
    within(screen.getByRole('table', { name: /DEĞİŞİKLİK TARİHÇESİ/ }))
      .getAllByRole('row')
      .slice(1)
      .map((r) => Array.from(r.children, (cell) => cell.textContent))
  expect(rows()).toEqual([
    ['20.12.2026 00:32', by, 'Mart 2026', '₺100', '₺120'],
    ['12.01.2026 11:05', '—', 'Q1 2026 (elle)', 'hedef yok', '₺300'],
    ['12.01.2026 11:05', by, 'Şubat 2026', '₺50', 'hedef yok'],
  ])
  expect(screen.getByText(/silinemez\. 3 değişiklik gösteriliyor\./)).toBeInTheDocument()

  await user.type(screen.getByLabelText('Aralık'), '5')
  await user.click(save())
  await screen.findByText('Hedefler kaydedildi.')
  expect(rows()[0]).toEqual(['20.12.2026 12:00', by, 'Aralık 2026', 'hedef yok', '₺5'])
  expect(rows()).toHaveLength(4)
})

test('AC-7/S-7: a year someone else saved is refused; what was typed stays', async () => {
  backend.targets[2026] = storedTargets(year2026)
  const { user } = await open()
  await user.clear(screen.getByLabelText('Aralık'))
  await user.type(screen.getByLabelText('Aralık'), '200.000')
  backend.targets[2026] = { ...storedTargets([1]), version: 2 }

  await user.click(save())

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Hedefler bu arada değişti; sayfayı yenileyip tekrar deneyin.',
  )
  expect(screen.getByLabelText('Aralık')).toHaveValue('200.000')
  expect(backend.targets[2026]?.months[0]).toBe('1.00')
})

test('AC-7: a newer version fetched in the background never carries the old typing through', async () => {
  backend.targets[2026] = storedTargets(year2026)
  const { user } = await open()
  await user.clear(screen.getByLabelText('Aralık'))
  await user.type(screen.getByLabelText('Aralık'), '200.000')

  // Someone else saves; looking at another year and back fetches 2026 again.
  backend.targets[2026] = { ...storedTargets([1]), version: 2 }
  await user.selectOptions(screen.getByLabelText('Mali yıl'), '2027')
  await screen.findByRole('table', { name: /^2027/ })
  expect(screen.getByLabelText('Aralık')).toHaveValue('')
  await user.selectOptions(screen.getByLabelText('Mali yıl'), '2026')
  await screen.findByRole('table', { name: /^2026/ })
  await waitFor(() => expect(backend.calls.filter((c) => c === 'targets 2026')).toHaveLength(1))
  expect(screen.getByLabelText('Aralık')).toHaveValue('200.000')

  await user.click(save())

  expect(await screen.findByRole('alert')).toHaveTextContent('Hedefler bu arada değişti')
  expect(sent()[0]).toContain('"version":1')
  expect(backend.targets[2026]?.months[0]).toBe('1.00')
})

test('AC-1: a read that started before a save never puts the old values back', async () => {
  const { user } = await open()
  let answer = () => {}
  const held = new Promise<void>((resolve) => (answer = resolve))
  const reads = { started: 0, answered: 0 }
  server.use(
    http.get('*/api/targets', async () => {
      const before = targetYear(2026)
      reads.started += 1
      await held
      reads.answered += 1
      return HttpResponse.json(before)
    }),
  )

  // The first save makes the page read the year again; that answer is still on its way.
  await user.type(screen.getByLabelText('Ocak'), '100')
  await user.click(save())
  await waitFor(() => expect(reads.started).toBe(1))
  await user.clear(screen.getByLabelText('Ocak'))
  await user.type(screen.getByLabelText('Ocak'), '250')
  await user.click(save())
  await waitFor(() => expect(backend.targets[2026]?.version).toBe(2))
  await screen.findByText('Hedefler kaydedildi.')

  answer()
  await waitFor(() => expect(reads.answered).toBe(reads.started))
  await delay(50)

  expect(screen.getByLabelText('Ocak')).toHaveValue('250')
  expect(within(row('Yıl')).getByText('₺250')).toBeInTheDocument()
})

test('saving keeps the focus on Kaydet and cannot be sent twice', async () => {
  let answer = () => {}
  const held = new Promise<void>((resolve) => (answer = resolve))
  const saves: string[] = []
  server.use(
    http.put('*/api/targets', async () => {
      saves.push('put')
      await held
      return HttpResponse.json(targetYear(2026))
    }),
  )
  const { user } = await open()

  await user.click(save())
  const button = await screen.findByRole('button', { name: 'Kaydediliyor…' })
  // A disabled button would drop the keyboard focus to the page (verify round 1, L-2).
  expect(button).toBeEnabled()
  expect(button).toHaveAttribute('aria-disabled', 'true')
  expect(button).toHaveFocus()
  await user.click(button)

  answer()
  expect(await screen.findByText('Hedefler kaydedildi.')).toBeInTheDocument()
  expect(save()).toHaveFocus()
  expect(save()).not.toHaveAttribute('aria-disabled')
  expect(saves).toHaveLength(1)
})

test('AC-1: Kaydet sends nothing while the chosen year is still loading', async () => {
  let answer = () => {}
  const held = new Promise<void>((resolve) => (answer = resolve))
  let started = 0
  server.use(
    http.get('*/api/targets', async ({ request }) => {
      if (new URL(request.url).searchParams.get('year') !== '2027') return undefined
      started += 1
      await held
      return HttpResponse.json(targetYear(2027))
    }),
  )
  const { user } = await open()

  await user.selectOptions(screen.getByLabelText('Mali yıl'), '2027')
  await waitFor(() => expect(started).toBe(1))
  // The table still shows 2026; saving now would store the year the Owner has just left.
  await user.click(save())
  await delay(50)
  expect(sent()).toHaveLength(0)
  expect(save()).toHaveAttribute('aria-disabled', 'true')

  answer()
  await waitFor(() => expect(save()).not.toHaveAttribute('aria-disabled'))
  await user.click(save())
  expect(await screen.findByText('Hedefler kaydedildi.')).toBeInTheDocument()
  expect(sent()).toHaveLength(1)
  expect(sent()[0]).toContain('"year":2027')
})

test('AC-2: a fiscal year from April names the calendar year of each month', async () => {
  server.use(
    http.get('*/api/targets', () =>
      HttpResponse.json({
        year: 2026,
        years: [2025, 2026, 2027],
        version: 1,
        months: Array.from({ length: 12 }, (_, i) => ({
          period: i < 9 ? `2026-${String(i + 4).padStart(2, '0')}` : `2027-0${i - 8}`,
          amount: i < 3 ? '10.00' : null,
        })),
        quarters: [1, 2, 3, 4].map((quarter) => ({
          quarter,
          monthsTotal: quarter === 1 ? '30.00' : null,
          manual: null,
          difference: null,
        })),
        total: '30.00',
        history: [],
      }),
    ),
  )
  await open()

  for (const label of ['Nisan 2026', 'Mayıs 2026', 'Haziran 2026'])
    expect(within(row('Q1')).getByLabelText(label)).toHaveValue('10')
  expect(within(row('Q4')).getByLabelText('Mart 2027')).toBeInTheDocument()
})

test('loading is announced and a failure shows the support code and recovers', async () => {
  let fail = true
  server.use(
    http.get('*/api/targets', async () => {
      await delay(20)
      return fail
        ? HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 })
        : undefined
    }),
  )
  signedInAs('Owner')
  const { user } = renderApp('/hedefler')

  expect(await screen.findByText('Hedefler yükleniyor…')).toHaveAttribute('role', 'status')
  const alert = await screen.findByRole('alert')
  expect(within(alert).getByText(TRACE_ID)).toBeInTheDocument()

  fail = false
  await user.click(within(alert).getByRole('button', { name: 'Tekrar dene' }))
  expect(await screen.findByLabelText('Ocak')).toBeInTheDocument()
})
