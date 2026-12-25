import { onlineManager } from '@tanstack/react-query'
import { act, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

async function openPlan(id: string, heading: string) {
  signedInAs('Owner')
  const app = renderApp(`/isler/${id}/plan`)
  await screen.findByRole('heading', { level: 1, name: heading })
  await screen.findByRole('button', { name: 'Planı kaydet' })
  return app
}

const row = (n: number) => within(screen.getByRole('group', { name: `${n}. satır` }))
const totals = () =>
  Array.from(document.querySelectorAll('.kv-row')).map((line) => line.textContent)

async function retype(
  user: { clear: (e: Element) => Promise<void>; type: (e: Element, t: string) => Promise<void> },
  n: number,
  text: string,
) {
  const amount = row(n).getByLabelText('Tutar (₺)')
  await user.clear(amount)
  await user.type(amount, text)
}

test('AC-5/S-5: a plan that does not sum to the contract is not saved; the difference is shown', async () => {
  const { user } = await openPlan('j-4', 'İŞ-004 · planı düzenle')

  expect(
    screen.getByText(
      'Web Portalı · Vega Lojistik · sözleşme tutarı ₺100.000. Yalnız bekleyen satırlar değişir.',
    ),
  ).toBeInTheDocument()
  expect(row(3).getByLabelText('Ay')).toHaveDisplayValue('Şubat 2027')
  expect(row(3).getByLabelText('Tutar (₺)')).toHaveValue('33.333,34')
  expect(totals()).toEqual([
    'Sözleşme tutarı₺100.000,00',
    'Satırların toplamı₺100.000,00',
    'FarkYok',
  ])

  await retype(user, 3, '33.000,00')
  expect(totals().slice(1)).toEqual(['Satırların toplamı₺99.666,66', 'Fark₺333,34 eksik'])
  await user.click(screen.getByRole('button', { name: 'Planı kaydet' }))

  expect(screen.getByRole('alert')).toHaveTextContent(
    'Plan kaydedilmedi: satırların toplamı sözleşme tutarından ₺333,34 eksik.',
  )
  expect(backend.calls.some((c) => c.startsWith('plan'))).toBe(false)
})

test.each([
  ['33.333,33', 'Fark₺0,01 eksik'],
  ['33.333,35', 'Fark₺0,01 fazla'],
])('AC-5: one kuruş off (%s) is not saved', async (amount, difference) => {
  const { user } = await openPlan('j-4', 'İŞ-004 · planı düzenle')

  await retype(user, 3, amount)
  expect(totals().at(-1)).toBe(difference)
  await user.click(screen.getByRole('button', { name: 'Planı kaydet' }))
  expect(screen.getByRole('alert')).toBeInTheDocument()
  expect(backend.calls.some((c) => c.startsWith('plan'))).toBe(false)
})

test('AC-5: lines are removed and added; an equal total is saved with the ids it kept', async () => {
  const { user, router } = await openPlan('j-4', 'İŞ-004 · planı düzenle')

  await user.click(screen.getByRole('button', { name: 'Çıkar: 2. satır, Ocak 2027' }))
  const add = screen.getByRole('button', { name: 'Satır ekle' })
  expect(add).toHaveFocus()
  await user.click(add)
  expect(row(3).getByLabelText('Ay')).toHaveFocus()
  expect(row(3).getByLabelText('Ay')).toHaveDisplayValue('Mart 2027')
  await user.type(row(3).getByLabelText('Tutar (₺)'), '33333,33')
  await user.click(screen.getByRole('button', { name: 'Planı kaydet' }))

  const panel = within(await screen.findByRole('region', { name: 'İŞ-004 — gelir planı' }))
  expect(router.state.location.search).toBe('?is=j-4')
  expect(backend.calls).toContain(
    'plan {"version":1,"lines":[{"id":"line-2026-12","period":"2026-12","amount":"33333.33"},{"id":"line-2027-02","period":"2027-02","amount":"33333.34"},{"id":null,"period":"2027-03","amount":"33333.33"}]}',
  )
  expect(panel.getByText('Mart 2027')).toBeInTheDocument()
  expect(await screen.findByText('Elle düzenlendi')).toBeInTheDocument()
})

test('AC-5: an empty, zero or negative line is refused on its own field', async () => {
  const { user } = await openPlan('j-4', 'İŞ-004 · planı düzenle')

  await user.clear(row(1).getByLabelText('Tutar (₺)'))
  await retype(user, 2, '0')
  await retype(user, 3, '-5')
  await user.click(screen.getByRole('button', { name: 'Planı kaydet' }))

  expect(screen.getByRole('alert')).toHaveTextContent('Plan kaydedilmedi: 3 alan düzeltilmeli.')
  expect(row(1).getByLabelText('Tutar (₺)')).toHaveAccessibleDescription('Tutar girin.')
  for (const n of [2, 3])
    expect(row(n).getByLabelText('Tutar (₺)')).toHaveAccessibleDescription(
      "Tutar 0'dan büyük olmalı.",
    )
})

test('AC-5: a collected line is not editable and counts in the total', async () => {
  const line = backend.jobs[0]?.lines[0]
  if (line) line.status = 'Collected'
  await openPlan('j-4', 'İŞ-004 · planı düzenle')

  expect(screen.getAllByLabelText('Tutar (₺)')).toHaveLength(2)
  expect(row(1).getByLabelText('Ay')).toHaveDisplayValue('Ocak 2027')
  expect(totals()).toEqual([
    'Sözleşme tutarı₺100.000,00',
    'Tahsil edilen (değişmez)₺33.333,33',
    'Satırların toplamı₺100.000,00',
    'FarkYok',
  ])
})

test('R-6: an open-ended plan needs no total; the server’s line error shows on its line', async () => {
  server.use(
    http.put('*/api/jobs/:id/plan', () =>
      HttpResponse.json(
        {
          status: 400,
          errors: { 'lines[1].period': ['Süresiz işte satır en çok 2027-12 ayında olabilir.'] },
        },
        { status: 400 },
      ),
    ),
  )
  const { user } = await openPlan('j-3', 'İŞ-003 · planı düzenle')

  expect(
    screen.getByText('Süresiz işte toplam aranmaz; her satır kendi ayının tutarıdır.'),
  ).toBeInTheDocument()
  expect(screen.queryByText('Fark')).not.toBeInTheDocument()
  expect(within(row(1).getByLabelText('Ay')).getAllByRole('option').at(-1)).toHaveTextContent(
    'Aralık 2027',
  )
  await retype(user, 1, '45.000')
  await user.click(screen.getByRole('button', { name: 'Planı kaydet' }))

  await waitFor(() => {
    expect(row(2).getByLabelText('Ay')).toHaveAccessibleDescription(
      'Süresiz işte satır en çok 2027-12 ayında olabilir.',
    )
  })
})

test('AC-9: a job changed meanwhile is not saved; the page says so and keeps what was typed', async () => {
  const { user } = await openPlan('j-3', 'İŞ-003 · planı düzenle')
  const job = backend.jobs[1]
  if (job) job.version = 2

  await retype(user, 1, '45.000')
  await user.click(screen.getByRole('button', { name: 'Planı kaydet' }))

  expect(
    await screen.findByText('İş bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(row(1).getByLabelText('Tutar (₺)')).toHaveValue('45.000')
  expect(backend.jobs[1]?.lines[0]?.amount).toBe('40000.00')
})

test('AC-6: a closed job has no plan form; an unknown one is not found', async () => {
  signedInAs('Owner')
  const { unmount } = renderApp('/isler/j-1/plan')
  expect(await screen.findByRole('alert')).toHaveTextContent('Kapalı işin planı değiştirilemez.')
  expect(screen.queryByRole('button', { name: 'Planı kaydet' })).not.toBeInTheDocument()
  unmount()

  renderApp('/isler/yok/plan')
  expect(await screen.findByRole('alert')).toHaveTextContent('İş bulunamadı.')
})

// Review round 1, M-1: TanStack Query reads the job again when the network comes back. The rows stay
// as they were typed, so the save must carry the version they were copied with.
test('AC-9: after a reconnect brought a newer job, the open form still saves with its own version', async () => {
  const { user } = await openPlan('j-4', 'İŞ-004 · planı düzenle')
  await retype(user, 1, '33.333,32')
  await retype(user, 3, '33.333,35')
  const job = backend.jobs[0]
  if (!job) throw new Error('no job')
  job.version = 2
  job.title = 'Web Portalı 2'
  job.lines = job.lines.slice(0, 1).map((line) => ({ ...line, amount: '100000.00' }))

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await screen.findByText(/^Web Portalı 2 · Vega Lojistik/)
  await user.click(screen.getByRole('button', { name: 'Planı kaydet' }))

  expect(
    await screen.findByText('İş bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(backend.calls.filter((c) => c.startsWith('plan'))).toEqual([
    expect.stringContaining('{"version":1,'),
  ])
  expect(row(1).getByLabelText('Tutar (₺)')).toHaveValue('33.333,32')
  expect(job.lines[0]?.amount).toBe('100000.00')
})

test('AC-10: when the refetch after a reconnect fails, the open form and what was typed stay', async () => {
  const { user } = await openPlan('j-4', 'İŞ-004 · planı düzenle')
  await retype(user, 1, '33.333,32')
  await retype(user, 3, '33.333,35')
  let refused = 0
  server.use(
    http.get('*/api/jobs/:id', () => {
      refused += 1
      return HttpResponse.json({ status: 503 }, { status: 503 })
    }),
  )

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await waitFor(() => {
    expect(refused).toBe(1)
  })
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)))

  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  expect(row(1).getByLabelText('Tutar (₺)')).toHaveValue('33.333,32')
  await user.click(screen.getByRole('button', { name: 'Planı kaydet' }))
  await waitFor(() => {
    expect(backend.jobs[0]?.lines[0]?.amount).toBe('33333.32')
  })
})

// Review round 2, L-1: a failed read is not a fresh one, so the cached job may not open the form.
test('AC-9: with the job in the cache, the form waits for a read that succeeds', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/isler?is=j-4')
  const link = await screen.findByRole('link', { name: 'Planı düzenle' })
  let fail = true
  server.use(
    http.get('*/api/jobs/:id', () =>
      fail ? HttpResponse.json({ status: 503 }, { status: 503 }) : undefined,
    ),
  )

  await user.click(link)
  expect(await screen.findByRole('alert')).toHaveTextContent('Gelir planı yüklenemedi.')
  expect(screen.queryByRole('button', { name: 'Planı kaydet' })).not.toBeInTheDocument()

  fail = false
  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  expect(await screen.findByRole('button', { name: 'Planı kaydet' })).toBeInTheDocument()
  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
})

test('AC-9: a job that is gone when it is read again takes the open form with it', async () => {
  await openPlan('j-4', 'İŞ-004 · planı düzenle')
  server.use(http.get('*/api/jobs/:id', () => HttpResponse.json({ status: 404 }, { status: 404 })))

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))

  expect(await screen.findByRole('alert')).toHaveTextContent('İş bulunamadı.')
  expect(screen.queryByRole('button', { name: 'Planı kaydet' })).not.toBeInTheDocument()
})
