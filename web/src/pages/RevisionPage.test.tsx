import { onlineManager } from '@tanstack/react-query'
import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

function reconnect() {
  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
}

test('AC-3/S-4: a sent quote opens R1 next to its unchanged R0', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler/q-2/revizyon')

  expect(
    await screen.findByRole('heading', { level: 1, name: 'TKF-2026-002 · Hat Modernizasyonu' }),
  ).toBeInTheDocument()
  expect(screen.getByText(/Doruk Gıda · sorumlu Selim Boreas/)).toHaveTextContent(
    'Doruk Gıda · sorumlu Selim Boreas · GÖNDERİLDİ · 21 g',
  )
  const form = screen.getByRole('form', { name: 'Yeni revizyon: R1' })
  expect(
    within(form).getByText(
      "R0 müşteriye gönderildiği için değişmez. Kaydedince teklif REVİZYONDA olur; R1'i gönderince yeniden GÖNDERİLDİ olur.",
    ),
  ).toBeInTheDocument()
  expect(within(form).getByLabelText('Tutar (₺, KDV hariç)')).toHaveValue('1.250.000')
  const chain = screen.getByRole('region', { name: 'Revizyon zinciri' })
  expect(within(chain).getAllByRole('listitem')).toHaveLength(1)

  const amount = within(form).getByLabelText('Tutar (₺, KDV hariç)')
  await user.clear(amount)
  await user.type(amount, '1.100.000')
  fireEvent.change(within(form).getByLabelText('Geçerlilik tarihi'), {
    target: { value: '2027-01-31' },
  })
  await user.click(within(form).getByRole('button', { name: 'Revizyonu kaydet' }))

  const panel = await screen.findByRole('region', { name: 'TKF-2026-002 — revizyon zinciri' })
  expect(backend.calls).toContain(
    'revision {"amount":"1100000","validUntil":"2027-01-31","scopeNote":null,"version":1}',
  )
  const items = within(panel).getAllByRole('listitem')
  expect(items).toHaveLength(2)
  expect(items[0]).toHaveTextContent('R0₺1.250.000')
  expect(items[1]).toHaveTextContent('R1₺1.100.000 · geçerli')
  expect(items[1]).toHaveTextContent('gönderilmedi')
})

test('AC-3: a quote in revision edits its open revision; the sent ones stay out of the form', async () => {
  signedInAs('Sales')
  const { user } = renderApp('/teklifler/q-1/revizyon')

  const form = await screen.findByRole('form', { name: 'Revizyon R1' })
  expect(
    within(form).getByText('R1 henüz gönderilmedi; gönderene kadar düzenleyebilirsiniz.'),
  ).toBeInTheDocument()
  expect(within(form).getByLabelText('Tutar (₺, KDV hariç)')).toHaveValue('395.000')
  expect(within(form).getByLabelText('Kapsam notu')).toHaveValue('İndirimli')
  const chain = screen.getByRole('region', { name: 'Revizyon zinciri' })
  expect(within(chain).getAllByRole('listitem')).toHaveLength(1)

  const amount = within(form).getByLabelText('Tutar (₺, KDV hariç)')
  await user.clear(amount)
  await user.type(amount, '380000')
  await user.click(within(form).getByRole('button', { name: 'Revizyonu kaydet' }))

  await screen.findByRole('region', { name: 'TKF-2026-001 — revizyon zinciri' })
  expect(backend.calls).toContain(
    'revision-edit {"amount":"380000","validUntil":"2027-01-15","scopeNote":"İndirimli","version":1}',
  )
  expect(backend.quotes[0]?.revisions).toHaveLength(2)
})

test('AC-3: field errors are named and tied to their inputs', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler/q-2/revizyon')

  const form = await screen.findByRole('form', { name: 'Yeni revizyon: R1' })
  await user.clear(within(form).getByLabelText('Tutar (₺, KDV hariç)'))
  await user.type(within(form).getByLabelText('Tutar (₺, KDV hariç)'), '0')
  await user.click(within(form).getByRole('button', { name: 'Revizyonu kaydet' }))

  expect(within(form).getByRole('alert')).toHaveTextContent(
    'Revizyon kaydedilmedi: 1 alan düzeltilmeli.',
  )
  expect(within(form).getByLabelText('Tutar (₺, KDV hariç)')).toHaveAccessibleDescription(
    "Tutar 0'dan büyük olmalı.",
  )
  expect(backend.calls.some((c) => c.startsWith('revision'))).toBe(false)
})

test('R-11: a quote changed meanwhile keeps the typed values and says why', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler/q-2/revizyon')

  const form = await screen.findByRole('form', { name: 'Yeni revizyon: R1' })
  const quote = backend.quotes.find((q) => q.id === 'q-2')
  if (quote) quote.version = 7
  fireEvent.change(within(form).getByLabelText('Geçerlilik tarihi'), {
    target: { value: '2027-02-01' },
  })
  await user.click(within(form).getByRole('button', { name: 'Revizyonu kaydet' }))

  expect(
    await within(form).findByText('Teklif bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(within(form).getByLabelText('Geçerlilik tarihi')).toHaveValue('2027-02-01')
})

test('AC-4: a closed quote takes no revision', async () => {
  signedInAs('Owner')
  renderApp('/teklifler/q-3/revizyon')

  expect(await screen.findByRole('alert')).toHaveTextContent('Bu teklife şu an revizyon eklenemez.')
  expect(screen.queryByRole('form')).not.toBeInTheDocument()
})

test.each([
  ['1.5', 'Tutar kuruşsuz, tam lira olmalı.'],
  ['120000.50', 'Tutar kuruşsuz, tam lira olmalı.'],
  ['1.00.000', 'Tutar sayı olmalı.'],
])('spec 0011 AC-7: "%s" is refused on the field and nothing is sent', async (typed, message) => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler/q-2/revizyon')
  const form = await screen.findByRole('form', { name: 'Yeni revizyon: R1' })
  const amount = within(form).getByLabelText('Tutar (₺, KDV hariç)')

  await user.clear(amount)
  await user.type(amount, typed)
  fireEvent.change(within(form).getByLabelText('Geçerlilik tarihi'), {
    target: { value: '2027-01-31' },
  })
  await user.click(within(form).getByRole('button', { name: 'Revizyonu kaydet' }))

  expect(amount).toHaveAttribute('aria-invalid', 'true')
  expect(amount).toHaveAccessibleDescription(message)
  expect(backend.calls.some((c) => c.startsWith('revision'))).toBe(false)
})

test.each(['120.000', '120000'])('spec 0011 AC-7: "%s" is sent as 120000', async (typed) => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler/q-2/revizyon')
  const form = await screen.findByRole('form', { name: 'Yeni revizyon: R1' })
  const amount = within(form).getByLabelText('Tutar (₺, KDV hariç)')

  await user.clear(amount)
  await user.type(amount, typed)
  fireEvent.change(within(form).getByLabelText('Geçerlilik tarihi'), {
    target: { value: '2027-01-31' },
  })
  await user.click(within(form).getByRole('button', { name: 'Revizyonu kaydet' }))

  await screen.findByRole('region', { name: 'TKF-2026-002 — revizyon zinciri' })
  expect(backend.calls.find((c) => c.startsWith('revision'))).toContain('"amount":"120000"')
})

// B-28: TanStack Query reads the quote again when the network comes back. The fields stay as they were
// copied, so the save must carry the version (and the kind of save) they were copied with.
test('B-28: a revision someone else opened meanwhile is not overwritten after a reconnect', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler/q-2/revizyon')
  const form = await screen.findByRole('form', { name: 'Yeni revizyon: R1' })
  fireEvent.change(within(form).getByLabelText('Geçerlilik tarihi'), {
    target: { value: '2027-02-01' },
  })
  const quote = backend.quotes.find((q) => q.id === 'q-2')
  const first = quote?.revisions[0]
  if (!quote || !first) throw new Error('no quote')
  quote.revisions.push({ ...first, number: 1, amount: '99000.00', sentAt: null })
  quote.status = 'InRevision'
  quote.title = 'Başka Başlık'
  quote.version = 2

  reconnect()
  await screen.findByRole('heading', { level: 1, name: /Başka Başlık/ })
  await user.click(screen.getByRole('button', { name: 'Revizyonu kaydet' }))

  expect(
    await screen.findByText('Teklif bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(backend.calls.filter((c) => c.startsWith('revision'))).toEqual([
    expect.stringMatching(/^revision \{.*"version":1\}$/),
  ])
  expect(quote.revisions[1]?.amount).toBe('99000.00')
  expect(screen.getByLabelText('Geçerlilik tarihi')).toHaveValue('2027-02-01')
})

test('B-28: a read that fails after a reconnect keeps the open form and what was typed', async () => {
  signedInAs('Owner')
  renderApp('/teklifler/q-2/revizyon')
  await screen.findByRole('form', { name: 'Yeni revizyon: R1' })
  fireEvent.change(screen.getByLabelText('Geçerlilik tarihi'), { target: { value: '2027-02-01' } })
  let refused = 0
  server.use(
    http.get('*/api/quotes/:id', () => {
      refused += 1
      return HttpResponse.json({ status: 503 }, { status: 503 })
    }),
  )

  reconnect()
  await waitFor(() => expect(refused).toBe(1))
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)))

  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  expect(screen.getByLabelText('Geçerlilik tarihi')).toHaveValue('2027-02-01')
})

test('B-28: the form opens with a fresh read, not with the copy the pipeline left in the cache', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler?teklif=q-2')
  const link = await screen.findByRole('link', { name: 'Revizyon ekle' })
  const quote = backend.quotes.find((q) => q.id === 'q-2')
  if (!quote?.revisions[0]) throw new Error('no quote')
  quote.revisions[0].amount = '77000.00'
  quote.version = 5

  await user.click(link)

  expect(await screen.findByLabelText('Tutar (₺, KDV hariç)')).toHaveValue('77.000')
  fireEvent.change(screen.getByLabelText('Geçerlilik tarihi'), { target: { value: '2027-02-01' } })
  await user.click(screen.getByRole('button', { name: 'Revizyonu kaydet' }))
  await waitFor(() => expect(quote.revisions).toHaveLength(2))
})
