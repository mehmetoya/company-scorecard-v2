import { onlineManager } from '@tanstack/react-query'
import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

async function openForm(path = '/teklifler/yeni') {
  signedInAs('Sales')
  const app = renderApp(path)
  await screen.findByRole('option', { name: 'Vega Lojistik' })
  return app
}

const setDate = (value: string) => {
  fireEvent.change(screen.getByLabelText('Geçerlilik tarihi'), { target: { value } })
}

test('AC-2/S-3, AC-10: an empty form names every missing field at once, each tied to its input', async () => {
  const { user } = await openForm()

  expect(screen.getByRole('heading', { level: 1, name: 'Yeni teklif' })).toBeInTheDocument()
  expect(
    screen.getByText(
      'Kaydedince teklif TASLAK olarak açılır ve numarasını alır. Gönderene kadar değiştirebilirsiniz.',
    ),
  ).toBeInTheDocument()
  await user.click(screen.getByRole('button', { name: 'Taslak olarak kaydet' }))

  expect(screen.getByRole('alert')).toHaveTextContent('Teklif kaydedilmedi: 4 alan düzeltilmeli.')
  const expectations: [string, string][] = [
    ['Müşteri', 'Müşteri seçin.'],
    ['Başlık', 'Başlık girin.'],
    ['Tutar (₺, KDV hariç)', 'Tutar girin.'],
    ['Geçerlilik tarihi', 'Geçerlilik tarihi girin.'],
  ]
  for (const [label, message] of expectations) {
    const input = screen.getByLabelText(label)
    expect(input).toHaveAttribute('aria-invalid', 'true')
    expect(input).toHaveAccessibleDescription(message)
  }
  expect(screen.getByLabelText('Kapsam notu (isteğe bağlı)')).not.toHaveAttribute('aria-invalid')
  expect(backend.calls.some((c) => c.startsWith('create'))).toBe(false)
})

test.each([
  ['0', "Tutar 0'dan büyük olmalı."],
  ['-5', "Tutar 0'dan büyük olmalı."],
  ['1.500,50', 'Tutar kuruşsuz, tam lira olmalı.'],
  ['on bin', 'Tutar sayı olmalı.'],
])('AC-2: the amount %s is refused with "%s"', async (amount, message) => {
  const { user } = await openForm()

  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), amount)
  await user.click(screen.getByRole('button', { name: 'Taslak olarak kaydet' }))

  expect(screen.getByLabelText('Tutar (₺, KDV hariç)')).toHaveAccessibleDescription(message)
})

// Spec 0011, R-7 (B-23): a dot counts only as a thousands separator in its place.
test.each([
  ['1.5', 'Tutar kuruşsuz, tam lira olmalı.'],
  ['120000.50', 'Tutar kuruşsuz, tam lira olmalı.'],
  ['1.00.000', 'Tutar sayı olmalı.'],
])('spec 0011 AC-7: "%s" is refused on the field and nothing is sent', async (typed, message) => {
  const { user } = await openForm()
  const amount = screen.getByLabelText('Tutar (₺, KDV hariç)')

  await user.selectOptions(screen.getByLabelText('Müşteri'), 'Doruk Gıda')
  await user.type(screen.getByLabelText('Başlık'), 'Noktalı tutar')
  await user.type(amount, typed)
  setDate('2027-01-31')
  await user.click(screen.getByRole('button', { name: 'Taslak olarak kaydet' }))

  expect(amount).toHaveAttribute('aria-invalid', 'true')
  expect(amount).toHaveAccessibleDescription(message)
  expect(amount).toHaveValue(typed)
  expect(backend.calls.some((c) => c.startsWith('create'))).toBe(false)
})

test.each(['120.000', '120000'])('spec 0011 AC-7: "%s" is sent as 120000', async (typed) => {
  const { user } = await openForm()

  await user.selectOptions(screen.getByLabelText('Müşteri'), 'Doruk Gıda')
  await user.type(screen.getByLabelText('Başlık'), 'Noktalı tutar')
  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), typed)
  setDate('2027-01-31')
  await user.click(screen.getByRole('button', { name: 'Taslak olarak kaydet' }))

  await screen.findByRole('region', { name: /revizyon zinciri$/ })
  expect(backend.calls.find((c) => c.startsWith('create'))).toContain('"amount":"120000"')
})

test('AC-1/AC-2: a valid form opens a draft and shows it in the pipeline', async () => {
  const { user, router } = await openForm()

  await user.selectOptions(screen.getByLabelText('Müşteri'), 'Doruk Gıda')
  await user.type(screen.getByLabelText('Başlık'), 'Soğuk Oda Revizyonu')
  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), '450.000')
  setDate('2027-01-31')
  await user.type(screen.getByLabelText('Kapsam notu (isteğe bağlı)'), 'İki oda')
  await user.click(screen.getByRole('button', { name: 'Taslak olarak kaydet' }))

  expect(
    await screen.findByRole('region', { name: 'TKF-2026-005 — revizyon zinciri' }),
  ).toBeInTheDocument()
  expect(router.state.location.pathname).toBe('/teklifler')
  expect(backend.calls).toContain(
    'create {"customerId":"c-2","title":"Soğuk Oda Revizyonu","amount":"450000","validUntil":"2027-01-31","scopeNote":"İki oda"}',
  )
  const row = screen.getByRole('button', { name: 'Soğuk Oda Revizyonu' }).closest('tr')
  expect(within(row as HTMLElement).getByText('TASLAK')).toBeInTheDocument()
  expect(within(row as HTMLElement).getByText('₺450.000')).toBeInTheDocument()
})

test('AC-2: the server judges "before today" in the organization time zone; its message lands on the field', async () => {
  const { user } = await openForm()

  await user.selectOptions(screen.getByLabelText('Müşteri'), 'Doruk Gıda')
  await user.type(screen.getByLabelText('Başlık'), 'Geçmiş tarihli')
  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), '1000')
  setDate('2026-12-19')
  await user.click(screen.getByRole('button', { name: 'Taslak olarak kaydet' }))

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Teklif kaydedilmedi: 1 alan düzeltilmeli.',
  )
  expect(screen.getByLabelText('Geçerlilik tarihi')).toHaveAccessibleDescription(
    'Geçerlilik tarihi bugünden önce olamaz.',
  )
  expect(screen.getByLabelText('Başlık')).toHaveValue('Geçmiş tarihli')
})

test('AC-6: a customer added from the form is selected at once and the rest of the form stays', async () => {
  const { user } = await openForm()

  await user.type(screen.getByLabelText('Başlık'), 'Yeni iş')
  const add = screen.getByRole('button', { name: 'Yeni müşteri ekle' })
  expect(add).toHaveAttribute('aria-expanded', 'false')
  await user.click(add)
  const card = within(screen.getByRole('form', { name: 'Yeni müşteri' }))

  await user.type(card.getByLabelText('Unvan'), 'vega lojistik ')
  await user.click(card.getByRole('button', { name: 'Müşteriyi kaydet' }))
  expect(await card.findByText('Bu unvanla bir müşteri zaten var.')).toBeInTheDocument()
  expect(card.getByLabelText('Unvan')).toHaveAttribute('aria-invalid', 'true')

  await user.clear(card.getByLabelText('Unvan'))
  await user.type(card.getByLabelText('Unvan'), 'Kuzey Enerji')
  await user.click(card.getByRole('button', { name: 'Müşteriyi kaydet' }))

  await waitFor(() => {
    expect(screen.queryByRole('form', { name: 'Yeni müşteri' })).not.toBeInTheDocument()
  })
  expect(screen.getByLabelText('Müşteri')).toHaveDisplayValue('Kuzey Enerji')
  expect(screen.getByLabelText('Başlık')).toHaveValue('Yeni iş')
  expect(backend.customers.map((c) => c.title)).toContain('Kuzey Enerji')
})

test('AC-3: a draft opens with its R0 values and is saved in place', async () => {
  const { user } = await openForm('/teklifler/q-4/duzenle')

  expect(
    await screen.findByRole('heading', { level: 1, name: 'TKF-2026-004 · taslağı düzenle' }),
  ).toBeInTheDocument()
  expect(screen.getByLabelText('Müşteri')).toHaveDisplayValue('Atlas Tekstil')
  expect(screen.getByLabelText('Başlık')).toHaveValue('Saha Veri Toplama')
  expect(screen.getByLabelText('Tutar (₺, KDV hariç)')).toHaveValue('210.000')
  expect(screen.getByLabelText('Geçerlilik tarihi')).toHaveValue('2027-01-31')
  expect(screen.getByRole('link', { name: 'Vazgeç' })).toHaveAttribute(
    'href',
    '/teklifler?teklif=q-4',
  )
  await user.clear(screen.getByLabelText('Tutar (₺, KDV hariç)'))
  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), '220.000')
  await user.click(screen.getByRole('button', { name: 'Taslağı kaydet' }))

  const panel = await screen.findByRole('region', { name: 'TKF-2026-004 — revizyon zinciri' })
  expect(backend.calls).toContain(
    'draft-edit {"customerId":"c-3","title":"Saha Veri Toplama","amount":"220000","validUntil":"2027-01-31","scopeNote":null,"version":1}',
  )
  // Still one version: a draft's R0 changes in place.
  const items = within(panel).getAllByRole('listitem')
  expect(items).toHaveLength(1)
  expect(items[0]).toHaveTextContent('R0₺220.000')
})

test('AC-7: finance may not open the quote form', async () => {
  signedInAs('Finance')
  renderApp('/teklifler/yeni')

  expect(
    await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
  ).toBeInTheDocument()
})

test('B-28: a draft someone else changed is not overwritten after a reconnect', async () => {
  const { user } = await openForm('/teklifler/q-4/duzenle')
  const title = await screen.findByLabelText('Başlık')
  await user.clear(title)
  await user.type(title, 'Benim Başlığım')
  const quote = backend.quotes.find((q) => q.id === 'q-4')
  if (!quote) throw new Error('no quote')
  quote.title = 'Başkasının Başlığı'
  quote.number = 'TKF-2026-904'
  quote.version = 2

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await screen.findByRole('heading', { level: 1, name: /^TKF-2026-904/ })
  await user.click(screen.getByRole('button', { name: 'Taslağı kaydet' }))

  expect(
    await screen.findByText('Teklif bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(quote.title).toBe('Başkasının Başlığı')
  expect(screen.getByLabelText('Başlık')).toHaveValue('Benim Başlığım')
})

test('B-28: a customer list that cannot be loaded says so under the field', async () => {
  server.use(http.get('*/api/customers', () => HttpResponse.json({ status: 500 }, { status: 500 })))
  signedInAs('Sales')
  const { user } = renderApp('/teklifler/yeni')

  const customer = await screen.findByLabelText('Müşteri')
  await waitFor(() =>
    expect(customer).toHaveAccessibleDescription('Müşteriler yüklenemedi; sayfayı yenileyin.'),
  )
  await user.click(screen.getByRole('button', { name: 'Taslak olarak kaydet' }))
  expect(customer).toHaveAccessibleDescription(
    'Müşteri seçin. Müşteriler yüklenemedi; sayfayı yenileyin.',
  )
})
