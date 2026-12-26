import { onlineManager } from '@tanstack/react-query'
import { act, screen, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { TRACE_ID, backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

async function openList(path = '/giderler') {
  signedInAs('Finance')
  const app = renderApp(path)
  await screen.findByRole('heading', { name: /^Giderler — / })
  return app
}

const rowTexts = (table: HTMLElement) =>
  within(table)
    .getAllByRole('row')
    .map((row) =>
      Array.from(row.querySelectorAll('th, td'), (cell) => cell.textContent).slice(0, 5),
    )

test('AC-1, AC-2/S-1: this month with its rows, series and total', async () => {
  await openList()

  expect(
    screen.getByRole('heading', { name: 'Giderler — Aralık 2026, ₺106.000,50' }),
  ).toBeInTheDocument()
  expect(rowTexts(screen.getByRole('table', { name: 'Aralık 2026 giderleri' }))).toEqual([
    ['Tarih', 'Kategori', 'Açıklama', 'Tekrar', 'Tutar'],
    ['23.12.2026', 'Vergi ve SGK', 'Geçici vergi', 'Tek sefer', '₺9.500'],
    ['10.12.2026', 'Pazarlama', 'Fuar standı', 'Tek sefer', '₺12.000'],
    ['01.12.2026', 'Personel', 'Maaşlar', 'AYLIK', '₺62.000'],
    ['01.12.2026', 'Kira', 'Ofis kirası', 'AYLIK', '₺18.000'],
    ['01.12.2026', 'Yazılım', '—', 'AYLIKson ay Haziran 2027', '₺4.500,50'],
    ['Toplam', '₺106.000,50', ''],
  ])
  expect(screen.getByRole('link', { name: 'Maaşlar: Düzenle' })).toHaveAttribute(
    'href',
    '/giderler/e-3/duzenle?ay=2026-12',
  )
  // Without a description the category names the row.
  expect(screen.getByRole('button', { name: 'Yazılım: Sil' })).toBeInTheDocument()
})

test('AC-2/S-1: another month shows its own expenses and stays in the address', async () => {
  const { user, router } = await openList()

  await user.selectOptions(screen.getByLabelText('Ay'), 'Temmuz 2027')

  expect(
    await screen.findByRole('heading', { name: 'Giderler — Temmuz 2027, ₺80.000' }),
  ).toBeInTheDocument()
  expect(rowTexts(screen.getByRole('table')).map((row) => row[2])).toEqual([
    'Açıklama',
    'Maaşlar',
    'Ofis kirası',
    '',
  ])
  expect(router.state.location.search).toBe('?ay=2027-07')
  expect(screen.getByRole('link', { name: 'Yeni gider' })).toHaveAttribute(
    'href',
    '/giderler/yeni?ay=2027-07',
  )
})

test('S-1: a category filters the rows and their total; the heading keeps the month', async () => {
  const { user } = await openList()

  await user.selectOptions(await screen.findByLabelText('Kategori'), 'Kira')

  expect(await screen.findByRole('rowheader', { name: 'Toplam' })).toBeInTheDocument()
  await vi.waitFor(() => expect(screen.getAllByRole('row')).toHaveLength(3))
  expect(screen.getAllByRole('row')[2]).toHaveTextContent('Toplam₺18.000')
  expect(
    screen.getByRole('heading', { name: 'Giderler — Aralık 2026, ₺106.000,50' }),
  ).toBeInTheDocument()

  await user.selectOptions(screen.getByLabelText('Kategori'), 'Diğer')
  expect(
    await screen.findByRole('heading', { name: 'Bu kategoride gider yok' }),
  ).toBeInTheDocument()
})

test('S-2: a month without expenses says so and offers a new one', async () => {
  await openList('/giderler?ay=2025-11')

  expect(screen.getByRole('heading', { name: 'Bu ayda gider yok' })).toBeInTheDocument()
  expect(
    screen.getByText(
      'Kasım 2025 için gider girilmemiş. Başka bir ay seçin ya da yeni gider ekleyin.',
    ),
  ).toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'Yeni gider' })).toBeInTheDocument()
})

test('AC-1/S-6: deleting asks first, then the row and its amount are gone', async () => {
  const { user } = await openList()

  const opener = screen.getByRole('button', { name: 'Fuar standı: Sil' })
  await user.click(opener)
  let dialog = screen.getByRole('dialog', { name: 'Gideri sil' })
  expect(dialog).toHaveTextContent(
    'Fuar standı · Pazarlama · 10.12.2026 · ₺12.000. Gider listeden ve karnedeki toplamlardan çıkar. Bu işlem geri alınamaz.',
  )
  // S-6: the one button here that cannot be undone looks it.
  expect(within(dialog).getByRole('button', { name: 'Gideri sil' })).toHaveClass('button-danger')
  await user.click(within(dialog).getByRole('button', { name: 'Vazgeç' }))
  expect(opener).toHaveFocus()
  expect(backend.calls.some((c) => c.startsWith('expense-delete'))).toBe(false)

  await user.click(opener)
  dialog = screen.getByRole('dialog', { name: 'Gideri sil' })
  await user.click(within(dialog).getByRole('button', { name: 'Gideri sil' }))

  expect(
    await screen.findByRole('heading', { name: 'Giderler — Aralık 2026, ₺94.000,50' }),
  ).toBeInTheDocument()
  expect(backend.calls).toContain('expense-delete e-2 {"version":1}')
  expect(screen.queryByText('Fuar standı')).not.toBeInTheDocument()
  expect(screen.getByText('Fuar standı silindi.')).toHaveAttribute('role', 'status')
  expect(screen.getByRole('link', { name: 'Yeni gider' })).toHaveFocus()
})

test('S-6, R-8: deleting a series says every month goes and names the way to end it', async () => {
  const { user } = await openList()

  await user.click(screen.getByRole('button', { name: 'Maaşlar: Sil' }))

  const dialog = screen.getByRole('dialog', { name: 'Gideri sil' })
  expect(dialog).toHaveTextContent('geçmiş aylar dahil bütün ayları')
  expect(dialog).toHaveTextContent('düzenleyip son ay verin')
})

test('AC-8/S-6: a delete that lost to another change is explained and nothing is removed', async () => {
  const { user } = await openList()
  await user.click(screen.getByRole('button', { name: 'Fuar standı: Sil' }))
  backend.expenses = backend.expenses.map((e) => ({ ...e, version: 2 }))

  const dialog = screen.getByRole('dialog', { name: 'Gideri sil' })
  await user.click(within(dialog).getByRole('button', { name: 'Gideri sil' }))

  expect(await within(dialog).findByRole('alert')).toHaveTextContent(
    'Gider bu arada değişti; sayfayı yenileyip tekrar deneyin.',
  )
  expect(backend.expenses).toHaveLength(5)
})

test('a failed list shows the support code and can be asked again', async () => {
  let fail = true
  server.use(
    http.get('*/api/expenses', () =>
      fail
        ? HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 })
        : HttpResponse.json({
            month: '2026-12',
            monthTotal: '0.00',
            listTotal: '0.00',
            items: [],
          }),
    ),
  )
  signedInAs('Owner')
  const { user } = renderApp('/giderler')

  const alert = await screen.findByRole('alert')
  expect(alert).toHaveTextContent('Giderler yüklenemedi')
  expect(within(alert).getByText(TRACE_ID)).toBeInTheDocument()

  fail = false
  await user.click(within(alert).getByRole('button', { name: 'Tekrar dene' }))
  expect(await screen.findByRole('heading', { name: 'Bu ayda gider yok' })).toBeInTheDocument()
})

test('AC-8: an expense read again while the delete dialog is open is refused with the version it opened with', async () => {
  const { user } = await openList()
  await user.click(screen.getByRole('button', { name: 'Fuar standı: Sil' }))
  backend.expenses = backend.expenses.map((e) =>
    e.id === 'e-2' ? { ...e, version: 2, description: 'Değişen' } : e,
  )

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await screen.findByText('Değişen')
  const dialog = within(screen.getByRole('dialog', { name: 'Gideri sil' }))
  await user.click(dialog.getByRole('button', { name: 'Gideri sil' }))

  expect(await dialog.findByRole('alert')).toHaveTextContent(
    'Gider bu arada değişti; sayfayı yenileyip tekrar deneyin.',
  )
  expect(backend.calls).toContain('expense-delete e-2 {"version":1}')
  expect(backend.expenses).toHaveLength(5)
})

test('AC-8/S-6: deleting an expense someone deleted meanwhile says so', async () => {
  const { user } = await openList()
  await user.click(screen.getByRole('button', { name: 'Fuar standı: Sil' }))
  backend.expenses = backend.expenses.filter((e) => e.id !== 'e-2')

  const dialog = within(screen.getByRole('dialog', { name: 'Gideri sil' }))
  await user.click(dialog.getByRole('button', { name: 'Gideri sil' }))

  expect(await dialog.findByRole('alert')).toHaveTextContent(
    'Gider bulunamadı; bu arada silinmiş olabilir.',
  )
})

test('S-1: while another month is on its way, nothing of the old month stands under the new one', async () => {
  const { user } = await openList()
  let answer = () => {}
  const held = new Promise<void>((resolve) => {
    answer = resolve
  })
  server.use(
    http.get('*/api/expenses', async () => {
      await held
      return HttpResponse.json({
        month: '2027-01',
        monthTotal: '0.00',
        listTotal: '0.00',
        items: [],
      })
    }),
  )

  await user.selectOptions(screen.getByLabelText('Ay'), 'Ocak 2027')

  expect(screen.getByText('Giderler yükleniyor…')).toBeInTheDocument()
  expect(screen.getByRole('heading', { level: 1, name: 'Giderler' })).toBeInTheDocument()
  expect(screen.queryByRole('table')).not.toBeInTheDocument()
  answer()
  expect(
    await screen.findByRole('heading', { name: 'Giderler — Ocak 2027, ₺0' }),
  ).toBeInTheDocument()
})

// docs/conventions.md, Known traps (shownData): a fault keeps what is on screen, an answer does not.
async function readAgain(status: number) {
  const app = await openList()
  let reads = 0
  server.use(
    http.get('*/api/expenses', () => {
      reads += 1
      return HttpResponse.json({ status, traceId: TRACE_ID }, { status })
    }),
  )
  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await vi.waitFor(() => expect(reads).toBeGreaterThan(0))
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)))
  return app
}

test('a list that cannot be read again for now stays on screen', async () => {
  await readAgain(500)

  expect(screen.getByRole('table', { name: 'Aralık 2026 giderleri' })).toBeInTheDocument()
  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
})

test('AC-6: once the role is gone, so are the expenses and their total', async () => {
  await readAgain(403)

  expect(screen.getByRole('alert')).toHaveTextContent('Giderler yüklenemedi')
  expect(screen.queryByRole('table')).not.toBeInTheDocument()
  expect(screen.getByRole('heading', { level: 1, name: 'Giderler' })).toBeInTheDocument()
})

test('B-29: the month filter reaches the first and the last expense', async () => {
  const [fair] = backend.expenses.filter((e) => e.id === 'e-2')
  if (!fair) throw new Error('no expense')
  backend.expenses.push(
    { ...fair, id: 'e-old', date: '2019-03-05', description: 'Eski sunucu' },
    { ...fair, id: 'e-late', date: '2031-07-05', description: 'Kira depozitosu' },
  )
  signedInAs('Owner')
  const { user } = renderApp('/giderler')
  await screen.findByRole('option', { name: 'Mart 2019' })
  const months = within(screen.getByLabelText('Ay')).getAllByRole('option')
  expect(months[0]).toHaveTextContent('Mart 2019')
  expect(months.at(-1)).toHaveTextContent('Temmuz 2031')

  await user.selectOptions(screen.getByLabelText('Ay'), 'Mart 2019')
  expect(await screen.findByText('Eski sunucu')).toBeInTheDocument()
  expect(screen.getByRole('option', { name: 'Temmuz 2031' })).toBeInTheDocument()
})
