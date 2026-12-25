import { onlineManager } from '@tanstack/react-query'
import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { TRACE_ID, backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

const setDate = (date: string) =>
  fireEvent.change(screen.getByLabelText('Tarih'), { target: { value: date } })

async function openForm(path = '/giderler/yeni?ay=2026-12') {
  signedInAs('Finance')
  const app = renderApp(path)
  await screen.findByLabelText('Tarih')
  return app
}

test('AC-1/S-3: an expense ahead of today is saved with its kuruş and shown in its month', async () => {
  const { user, router } = await openForm()

  setDate('2027-03-15')
  await user.selectOptions(screen.getByLabelText('Kategori'), 'Pazarlama')
  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), '15.000,50')
  await user.type(screen.getByLabelText('Açıklama (isteğe bağlı)'), ' Fuar yolculuğu ')
  await user.click(screen.getByRole('button', { name: 'Gideri kaydet' }))

  expect(await screen.findByRole('cell', { name: 'Fuar yolculuğu' })).toBeInTheDocument()
  expect(backend.calls).toContain(
    'expense-create {"date":"2027-03-15","categoryId":"cat-3","amount":"15000.50","description":"Fuar yolculuğu","recurrence":"None","lastMonth":null}',
  )
  expect(router.state.location.pathname + router.state.location.search).toBe('/giderler?ay=2027-03')
})

test('AC-1/S-3: wrong fields are counted, marked and explained; nothing is sent', async () => {
  const { user } = await openForm()

  setDate('2026-12-15')
  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), '10,505')
  await user.click(screen.getByRole('button', { name: 'Gideri kaydet' }))

  expect(screen.getByRole('alert')).toHaveTextContent('Gider kaydedilmedi: 2 alan düzeltilmeli.')
  expect(screen.getByLabelText('Kategori')).toHaveAttribute('aria-invalid', 'true')
  expect(screen.getByLabelText('Kategori')).toHaveAccessibleDescription('Kategori seçin.')
  expect(screen.getByLabelText('Tutar (₺, KDV hariç)')).toHaveAccessibleDescription(
    'Tutarda en çok iki kuruş hanesi olabilir.',
  )
  expect(backend.calls.some((c) => c.startsWith('expense-create'))).toBe(false)
})

test.each([
  ['0', "Tutar 0'dan büyük olmalı."],
  ['-5', /.+/],
  ['on lira', 'Tutar sayı olmalı; kuruş için virgül kullanın.'],
])('AC-1: the amount "%s" is refused at its field', async (amount, message) => {
  const { user } = await openForm()

  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), amount)
  await user.click(screen.getByRole('button', { name: 'Gideri kaydet' }))

  expect(screen.getByLabelText('Tutar (₺, KDV hariç)')).toHaveAccessibleDescription(message)
  expect(screen.getByLabelText('Tarih')).toHaveAccessibleDescription('Tarih girin.')
})

test('AC-2/S-3: a monthly expense takes an optional last month, not before its first', async () => {
  const { user } = await openForm()

  expect(screen.queryByLabelText('Son ay (isteğe bağlı)')).not.toBeInTheDocument()
  setDate('2026-12-31')
  await user.selectOptions(screen.getByLabelText('Kategori'), 'Kira')
  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), '18000')
  await user.click(screen.getByRole('radio', { name: 'Aylık' }))
  const lastMonth = screen.getByLabelText('Son ay (isteğe bağlı)')
  expect(lastMonth).toHaveDisplayValue('Süresiz')
  await user.selectOptions(lastMonth, 'Ocak 2027')
  setDate('2027-02-28')
  await user.click(screen.getByRole('button', { name: 'Gideri kaydet' }))
  expect(lastMonth).toHaveAccessibleDescription('Son ay başlangıç ayından önce olamaz.')
  expect(backend.calls.some((c) => c.startsWith('expense-create'))).toBe(false)

  await user.selectOptions(lastMonth, 'Süresiz')
  await user.click(screen.getByRole('button', { name: 'Gideri kaydet' }))
  await screen.findByRole('table')
  expect(backend.calls).toContain(
    'expense-create {"date":"2027-02-28","categoryId":"cat-2","amount":"18000.00","description":null,"recurrence":"Monthly","lastMonth":null}',
  )
})

test('AC-3/S-4: a new category is added and chosen; what was typed stays', async () => {
  const { user } = await openForm()
  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), '250')

  await user.click(screen.getByRole('button', { name: 'Yeni kategori ekle' }))
  const dialog = within(screen.getByRole('dialog', { name: 'Yeni kategori' }))
  expect(
    dialog.getByText(
      'Mevcut kategoriler: Personel, Kira, Pazarlama, Yazılım, Vergi ve SGK, Diğer. Kategori sonradan silinmez.',
    ),
  ).toBeInTheDocument()
  await user.type(dialog.getByLabelText('Kategori adı'), 'Seyahat')
  await user.click(dialog.getByRole('button', { name: 'Kategoriyi ekle' }))

  const category = await screen.findByLabelText('Kategori')
  await vi.waitFor(() => expect(category).toHaveDisplayValue('Seyahat'))
  expect(category).toHaveFocus()
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(screen.getByLabelText('Tutar (₺, KDV hariç)')).toHaveValue('250')
})

test('AC-3/S-4: a name that exists is refused at the field, naming the category', async () => {
  const { user } = await openForm()

  const opener = screen.getByRole('button', { name: 'Yeni kategori ekle' })
  await user.click(opener)
  const dialog = within(screen.getByRole('dialog', { name: 'Yeni kategori' }))
  await user.click(dialog.getByRole('button', { name: 'Kategoriyi ekle' }))
  expect(dialog.getByRole('alert')).toHaveTextContent('Kategori adı girin.')

  await user.type(dialog.getByLabelText('Kategori adı'), ' KİRA ')
  await user.click(dialog.getByRole('button', { name: 'Kategoriyi ekle' }))
  expect(await dialog.findByText('Bu adla bir kategori zaten var: Kira.')).toBeInTheDocument()
  expect(dialog.getByLabelText('Kategori adı')).toHaveAttribute('aria-invalid', 'true')

  await user.click(dialog.getByRole('button', { name: 'Vazgeç' }))
  expect(opener).toHaveFocus()
  expect(screen.getByLabelText('Kategori')).toHaveDisplayValue('Kategori seçin')
})

test('AC-2/S-5: editing a series warns about every month and returns to the month it came from', async () => {
  const { user, router } = await openForm('/giderler/e-5/duzenle?ay=2026-12')

  expect(screen.getByRole('heading', { name: 'Gideri düzenle' })).toBeInTheDocument()
  expect(screen.getByText('Yazılım · Haziran 2026 başlangıçlı, her ay')).toBeInTheDocument()
  expect(screen.getByRole('note')).toHaveTextContent(
    'Değişiklik serinin bütün aylarını, geçmiş ayları da etkiler.',
  )
  expect(screen.getByLabelText('Son ay (isteğe bağlı)')).toHaveDisplayValue('Haziran 2027')
  const amount = screen.getByLabelText('Tutar (₺, KDV hariç)')
  expect(amount).toHaveValue('4.500,50')
  await user.clear(amount)
  await user.type(amount, '5.000')
  await user.click(screen.getByRole('button', { name: 'Bütün seriyi kaydet' }))

  expect(
    await screen.findByRole('heading', { name: 'Giderler — Aralık 2026, ₺106.500' }),
  ).toBeInTheDocument()
  expect(backend.calls).toContain(
    'expense-edit {"version":1,"date":"2026-06-01","categoryId":"cat-4","amount":"5000.00","description":null,"recurrence":"Monthly","lastMonth":"2027-06"}',
  )
  expect(router.state.location.search).toBe('?ay=2026-12')
})

test('S-5: a one-time expense has no series warning', async () => {
  await openForm('/giderler/e-2/duzenle')

  expect(screen.queryByRole('note')).not.toBeInTheDocument()
  expect(screen.getByText('Fuar standı · Pazarlama')).toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Gideri kaydet' })).toBeInTheDocument()
})

test('AC-8: an edit that lost to another change is explained and keeps what was typed', async () => {
  const { user } = await openForm('/giderler/e-2/duzenle')
  backend.expenses = backend.expenses.map((e) => ({ ...e, version: 2 }))

  const amount = screen.getByLabelText('Tutar (₺, KDV hariç)')
  await user.clear(amount)
  await user.type(amount, '13.000')
  await user.click(screen.getByRole('button', { name: 'Gideri kaydet' }))

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Gider bu arada değişti; sayfayı yenileyip tekrar deneyin.',
  )
  expect(amount).toHaveValue('13.000')
})

test('an address without its expense says so', async () => {
  signedInAs('Owner')
  renderApp('/giderler/yok/duzenle')

  expect(await screen.findByRole('alert')).toHaveTextContent('Gider bulunamadı.')
  expect(screen.getByRole('link', { name: 'Giderlere dön' })).toHaveAttribute('href', '/giderler')
})

// Review round 1, M-1: the typed fields are a copy, so the save carries the version of that copy.
test('AC-8: after a reconnect brought a newer expense, the open form still saves with its own version', async () => {
  const { user } = await openForm('/giderler/e-2/duzenle')
  const amount = screen.getByLabelText('Tutar (₺, KDV hariç)')
  await user.clear(amount)
  await user.type(amount, '13.000')
  backend.expenses = backend.expenses.map((e) => ({ ...e, version: 2, description: 'Değişen' }))

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await screen.findByText('Değişen · Pazarlama')
  await user.click(screen.getByRole('button', { name: 'Gideri kaydet' }))

  expect(
    await screen.findByText('Gider bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(backend.calls.filter((c) => c.startsWith('expense-edit'))).toEqual([
    expect.stringContaining('{"version":1,'),
  ])
  expect(amount).toHaveValue('13.000')
  expect(backend.expenses.find((e) => e.id === 'e-2')?.amount).toBe('12000.00')
})

// Review round 1, L-1.
test('a failed read behind the open form leaves the form and what was typed', async () => {
  const { user } = await openForm('/giderler/e-2/duzenle')
  const amount = screen.getByLabelText('Tutar (₺, KDV hariç)')
  await user.clear(amount)
  await user.type(amount, '13.000')
  let failures = 0
  const fail = () => {
    failures += 1
    return HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 })
  }
  server.use(http.get('*/api/expenses/:id', fail), http.get('*/api/expense-categories', fail))

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await waitFor(() => expect(failures).toBeGreaterThan(0))
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)))

  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  expect(screen.getByLabelText('Tutar (₺, KDV hariç)')).toHaveValue('13.000')
})

test('AC-3: a category someone else added meanwhile is refused and then offered in the list', async () => {
  const { user } = await openForm()
  backend.categories.push({ id: 'cat-7', name: 'Seyahat' })
  expect(screen.queryByRole('option', { name: 'Seyahat' })).not.toBeInTheDocument()

  await user.click(screen.getByRole('button', { name: 'Yeni kategori ekle' }))
  const dialog = within(screen.getByRole('dialog', { name: 'Yeni kategori' }))
  await user.type(dialog.getByLabelText('Kategori adı'), 'seyahat')
  await user.click(dialog.getByRole('button', { name: 'Kategoriyi ekle' }))
  expect(await dialog.findByText('Bu adla bir kategori zaten var: Seyahat.')).toBeInTheDocument()
  expect(await dialog.findByText(/^Mevcut kategoriler: .*Seyahat\./)).toBeInTheDocument()
  await user.click(dialog.getByRole('button', { name: 'Vazgeç' }))

  await user.selectOptions(screen.getByLabelText('Kategori'), 'Seyahat')
  expect(screen.getByLabelText('Kategori')).toHaveValue('cat-7')
})

test('AC-8: saving an expense someone deleted meanwhile says so and keeps what was typed', async () => {
  const { user } = await openForm('/giderler/e-2/duzenle')
  backend.expenses = []
  await user.click(screen.getByRole('button', { name: 'Gideri kaydet' }))

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Gider bulunamadı; bu arada silinmiş olabilir.',
  )
  expect(screen.getByLabelText('Tutar (₺, KDV hariç)')).toHaveValue('12.000')
})

test.each(['0002-01-15', '0202-01-15', '1999-12-31', '2100-01-01'])(
  'S-3: the date %s, on the way to a real one, does not fill the last-month list',
  async (date) => {
    const { user } = await openForm()
    await user.click(screen.getByRole('radio', { name: 'Aylık' }))
    setDate(date)

    const options = within(screen.getByLabelText('Son ay (isteğe bağlı)')).getAllByRole('option')
    expect(options).toHaveLength(62)
    expect(options[1]).toHaveTextContent('Aralık 2026')
  },
)

test('AC-2: a last month picked for a monthly expense is not sent once it is one-time again', async () => {
  const { user } = await openForm()
  setDate('2026-12-15')
  await user.selectOptions(screen.getByLabelText('Kategori'), 'Kira')
  await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), '18000')
  await user.click(screen.getByRole('radio', { name: 'Aylık' }))
  await user.selectOptions(screen.getByLabelText('Son ay (isteğe bağlı)'), 'Mart 2027')
  await user.click(screen.getByRole('radio', { name: 'Yok — tek sefer' }))
  await user.click(screen.getByRole('button', { name: 'Gideri kaydet' }))

  await screen.findByRole('table')
  expect(backend.calls).toContain(
    'expense-create {"date":"2026-12-15","categoryId":"cat-2","amount":"18000.00","description":null,"recurrence":"None","lastMonth":null}',
  )
})

// docs/conventions.md, Known traps (shownData): a 403 or 404 is the server's answer, not a fault.
test.each([
  [403, 'Gider formu yüklenemedi.'],
  [404, 'Gider bulunamadı.'],
])('AC-6: a %i for the open expense takes the form away', async (status, message) => {
  await openForm('/giderler/e-2/duzenle')
  server.use(http.get('*/api/expenses/:id', () => HttpResponse.json({ status }, { status })))

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))

  expect(await screen.findByRole('alert')).toHaveTextContent(message)
  expect(screen.queryByLabelText('Tarih')).not.toBeInTheDocument()
  expect(screen.queryByText('Fuar standı · Pazarlama')).not.toBeInTheDocument()
})
