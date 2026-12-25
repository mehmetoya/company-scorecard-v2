import { fireEvent, screen, within } from '@testing-library/react'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'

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
