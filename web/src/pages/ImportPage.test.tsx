import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import type { ImportReport } from '../api/types'
import { TRACE_ID } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

const report = (over: Partial<ImportReport> = {}): ImportReport => ({
  saved: false,
  rowCount: 3,
  newCount: 2,
  skippedCount: 1,
  skippedRows: [4],
  newTotal: '1730000.00',
  ignoredColumns: [],
  errorCount: 0,
  errors: [],
  rows: [
    {
      row: 2,
      cells: ['Vega Otomasyon', 'Hat kontrol', '480000.00', '2027-01-15', '2026-12-02', null, null],
      skipped: false,
    },
    {
      row: 3,
      cells: ['Meridyen', 'Depo takip', '1250000.00', '2027-01-31', null, 'asli@boreas.test', null],
      skipped: false,
    },
    {
      row: 4,
      cells: ['Kıvanç Gıda', 'Bakım', '96000.00', '2026-12-30', '2026-11-20', null, null],
      skipped: true,
    },
  ],
  ...over,
})

/** Answers in turn; `sent` keeps each call with the body it carried. */
function answering(...answers: (ImportReport | Response)[]) {
  const sent: string[] = []
  server.use(
    http.post('*/api/import/*', async ({ request }) => {
      sent.push(`${new URL(request.url).pathname} ${await request.text()}`)
      const answer = answers.shift() ?? report()
      return answer instanceof Response ? answer : HttpResponse.json(answer)
    }),
  )
  return sent
}

const problem = (status: number, body: object) =>
  HttpResponse.json({ status, traceId: TRACE_ID, ...body }, { status })

const file = (name = 'acik-teklifler.xlsx', content = 'içerik') => new File([content], name)
const input = () => screen.findByLabelText<HTMLInputElement>('Doldurduğunuz dosya')
const press = (name: string) => screen.getByRole('button', { name })

test('S-1: the tabs follow the role, and a role without the right sees the no-access page', async () => {
  signedInAs('Sales')
  const sales = renderApp('/teklifler/ice-aktar')
  const tabs = await screen.findByRole('navigation', { name: 'Aktarılacak kayıt' })
  expect(
    within(tabs)
      .getAllByRole('link')
      .map((a) => a.textContent),
  ).toEqual(['Müşteriler', 'Açık teklifler'])
  expect(within(tabs).getByRole('link', { name: 'Açık teklifler' })).toHaveAttribute(
    'aria-current',
    'page',
  )
  sales.unmount()

  signedInAs('Finance')
  const finance = renderApp('/giderler/ice-aktar')
  expect(
    within(await screen.findByRole('navigation', { name: 'Aktarılacak kayıt' }))
      .getAllByRole('link')
      .map((a) => a.textContent),
  ).toEqual(['Giderler'])
  finance.unmount()

  const refused = renderApp('/musteriler/ice-aktar')
  await waitFor(() => expect(refused.container.querySelector('h1')).toBeInTheDocument())
  expect(screen.queryByLabelText('Doldurduğunuz dosya')).not.toBeInTheDocument()
})

test('S-1: each list leads to its import', async () => {
  signedInAs('Owner')
  const { user, router } = renderApp('/giderler')
  await user.click(await screen.findByRole('link', { name: 'Excel’den aktar' }))
  expect(router.state.location.pathname).toBe('/giderler/ice-aktar')
})

test('S-1: the template is downloaded under its own name', async () => {
  signedInAs('Sales')
  const names: string[] = []
  const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
    this: HTMLAnchorElement,
  ) {
    names.push(this.download)
  })
  URL.createObjectURL = vi.fn(() => 'blob:test')
  URL.revokeObjectURL = vi.fn()
  server.use(http.get('*/api/import/customers/template', () => new HttpResponse('xlsx')))
  const { user } = renderApp('/musteriler/ice-aktar')

  await user.click(await screen.findByRole('button', { name: 'Müşteri şablonunu indir' }))
  await waitFor(() => expect(names).toEqual(['musteri-sablonu.xlsx']))

  server.use(http.get('*/api/import/customers/template', () => HttpResponse.error()))
  await user.click(press('Müşteri şablonunu indir'))
  expect(await screen.findByRole('alert')).toHaveTextContent('Şablon indirilemedi.')
  click.mockRestore()
})

test('S-2: a file that cannot be right is refused before it is sent', async () => {
  signedInAs('Owner')
  const sent = answering()
  renderApp('/musteriler/ice-aktar')

  fireEvent.click(await screen.findByRole('button', { name: 'Önizle' }))
  expect(await input()).toHaveAccessibleDescription(/^Yalnız \.xlsx.* Dosya seçin\.$/)
  expect(await input()).toHaveFocus()

  fireEvent.change(await input(), { target: { files: [file('musteriler.xls')] } })
  expect(await input()).not.toHaveAttribute('aria-invalid')
  fireEvent.click(press('Önizle'))
  expect(await screen.findByText(/^Yalnız \.xlsx dosyası yüklenebilir/)).toBeInTheDocument()

  const large = file()
  Object.defineProperty(large, 'size', { value: 5 * 1024 * 1024 + 1 })
  fireEvent.change(await input(), { target: { files: [large] } })
  fireEvent.click(press('Önizle'))
  expect(await screen.findByText(/^Dosya 5 MB’tan büyük/)).toBeInTheDocument()

  const changed = file()
  changed.arrayBuffer = () => Promise.reject(new DOMException('changed', 'NotReadableError'))
  fireEvent.change(await input(), { target: { files: [changed] } })
  fireEvent.click(press('Önizle'))
  expect(await screen.findByText(/^Dosya okunamadı; seçtikten sonra/)).toBeInTheDocument()
  expect(sent).toEqual([])
})

test('S-2: what the server says about the file stands at the field', async () => {
  signedInAs('Owner')
  answering(problem(400, { errors: { file: ['Dosyada aktarılacak satır yok.'] } }))
  const { user } = renderApp('/musteriler/ice-aktar')

  await user.upload(await input(), file())
  await user.click(press('Önizle'))

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Dosya okunmadı. Hiçbir kayıt oluşmadı.',
  )
  expect(await input()).toHaveAccessibleDescription(/Dosyada aktarılacak satır yok\.$/)
  expect(await input()).toHaveAttribute('aria-invalid', 'true')
  expect(await input()).toHaveFocus()
})

test('S-3: errors name the row, the column and the value; nothing can be saved', async () => {
  signedInAs('Owner')
  answering(
    report({
      errorCount: 240,
      errors: [
        {
          row: 7,
          column: 'C',
          header: 'Tutar',
          value: '12.500,75',
          message: 'Tutar kuruşsuz, tam lira olmalı.',
        },
        {
          row: 12,
          column: 'A',
          header: 'Müşteri',
          value: '',
          message: 'Müşterinin unvanını girin.',
        },
      ],
      rows: [],
    }),
  )
  const { user } = renderApp('/teklifler/ice-aktar')

  await user.upload(await input(), file())
  await user.click(press('Önizle'))

  const heading = await screen.findByRole('heading', { name: 'Hatalı satırlar' })
  expect(heading).toHaveFocus()
  expect(heading).toHaveAccessibleDescription(/240 hata var\. Hiçbir kayıt oluşmadı\./)
  const rows = within(screen.getByRole('table', { name: /240 hatanın ilk 2 tanesi/ })).getAllByRole(
    'row',
  )
  expect(rows[1]).toHaveTextContent('7C · Tutar12.500,75Tutar kuruşsuz, tam lira olmalı.')
  expect(rows[2]).toHaveTextContent('12A · Müşteri(boş)Müşterinin unvanını girin.')
  expect(screen.queryByRole('button', { name: /kaydet/ })).not.toBeInTheDocument()
  // The corrected file is uploaded right here.
  expect(await input()).toBeInTheDocument()
})

test('S-4, S-5: the preview asks, and exactly the previewed bytes are saved', async () => {
  signedInAs('Owner')
  const sent = answering(
    report({ ignoredColumns: ['Notlarım'] }),
    report({ saved: true, newCount: 2, skippedCount: 1 }),
  )
  const { user, router } = renderApp('/teklifler/ice-aktar')

  const chosen = file()
  await user.upload(await input(), chosen)
  await user.click(press('Önizle'))

  const heading = await screen.findByRole('heading', { name: 'Önizleme' })
  expect(heading).toHaveFocus()
  expect(heading).toHaveAccessibleDescription(
    'acik-teklifler.xlsx: 2 yeni teklif, toplam ₺1.730.000. 1 satır daha önce aktarılmış, atlanacak (satır 4). Şablonda olmayan sütunlar okunmadı: Notlarım.',
  )
  const rows = within(screen.getByRole('table', { name: 'Önizleme' })).getAllByRole('row')
  expect(rows[1]).toHaveTextContent(
    '2Vega OtomasyonHat kontrol₺480.00015.01.2027Gönderildi · 02.12.2026Yeni',
  )
  // Only what a user wrote may break inside a word; a date never does.
  const cells = within(rows[1] as HTMLElement).getAllByRole('cell')
  expect(cells.map((c) => c.classList.contains('wrap'))).toEqual([
    false,
    true,
    true,
    false,
    false,
    false,
    false,
  ])
  expect(rows[2]).toHaveTextContent('Sorumlu: asli@boreas.test')
  expect(rows[2]).toHaveTextContent('Taslak')
  expect(rows[3]).toHaveTextContent('Daha önce aktarıldı, atlanacak')

  chosen.arrayBuffer = () => Promise.reject(new Error('must not be read again'))
  await user.click(press('2 teklifi kaydet'))

  expect(await screen.findByRole('heading', { name: '2 teklif kaydedildi' })).toHaveFocus()
  expect(sent).toEqual(['/api/import/quotes/preview içerik', '/api/import/quotes içerik'])
  await user.click(screen.getByRole('link', { name: 'Teklif Hattı’na git' }))
  expect(router.state.location.pathname).toBe('/teklifler')
})

test('S-4: cancelling starts over without saving', async () => {
  signedInAs('Owner')
  const sent = answering()
  const { user } = renderApp('/teklifler/ice-aktar')
  await user.upload(await input(), file())
  await user.click(press('Önizle'))
  await user.click(await screen.findByRole('button', { name: 'Vazgeç' }))

  expect((await input()).files).toHaveLength(0)
  // The button that was pressed is gone: the focus goes to what comes next, not to the page.
  expect(await input()).toHaveFocus()
  expect(sent).toHaveLength(1)
})

test('S-4: the file cannot be changed while it is read, so the preview names what was sent', async () => {
  signedInAs('Owner')
  let release = () => {}
  const held = new Promise<void>((resolve) => (release = resolve))
  server.use(
    http.post('*/api/import/*', async () => {
      await held
      return HttpResponse.json(report())
    }),
  )
  const { user } = renderApp('/teklifler/ice-aktar')
  await user.upload(await input(), file('a.xlsx'))
  await user.click(press('Önizle'))

  expect(await input()).toBeDisabled()
  release()
  expect(await screen.findByRole('heading', { name: 'Önizleme' })).toHaveAccessibleDescription(
    /^a\.xlsx: /,
  )
})

test('S-6: a file whose rows are all known has nothing to save', async () => {
  signedInAs('Owner')
  answering(report({ newCount: 0, skippedCount: 3, newTotal: null }))
  const { user } = renderApp('/teklifler/ice-aktar')
  await user.upload(await input(), file())
  await user.click(press('Önizle'))

  expect(
    await screen.findByRole('heading', { name: 'Yeni kayıt yok' }),
  ).toHaveAccessibleDescription(
    'Bu dosyadaki 3 satırın hepsi daha önce aktarılmış. Kaydedilecek yeni kayıt yok.',
  )
  expect(screen.queryByRole('button', { name: /kaydet/ })).not.toBeInTheDocument()
})

test.each([
  [problem(409, { code: 'import_changed' }), 'Kayıtlar bu arada değişti'],
  [problem(429, { code: 'rate_limited' }), 'Kısa sürede çok dosya yüklediniz'],
  [HttpResponse.error(), 'mükerrer kayıt oluşmaz'],
])('a save that did not go through says what to do next (%#)', async (answer, message) => {
  signedInAs('Owner')
  const sent = answering(report(), answer)
  const { user } = renderApp('/teklifler/ice-aktar')
  await user.upload(await input(), file())
  await user.click(press('Önizle'))
  await user.click(await screen.findByRole('button', { name: '2 teklifi kaydet' }))

  expect(await screen.findByRole('alert')).toHaveTextContent(message)
  expect(await input()).toBeInTheDocument()
  expect(screen.queryByRole('heading', { name: 'Önizleme' })).not.toBeInTheDocument()

  expect(await input()).toHaveFocus()

  // The field came back empty: nothing it does not show can be sent.
  expect((await input()).files).toHaveLength(0)
  await user.click(press('Önizle'))
  expect(await input()).toHaveAccessibleDescription(/Dosya seçin\.$/)
  expect(sent).toHaveLength(2)
})

test('customers and expenses are shown in their own columns', async () => {
  signedInAs('Owner')
  answering(
    report({
      rowCount: 1,
      newCount: 1,
      skippedCount: 0,
      newTotal: null,
      rows: [{ row: 2, cells: ['Ilgaz', null, null, '0312', 'sanayi, bayi'], skipped: false }],
    }),
    report({
      rowCount: 150,
      newCount: 150,
      skippedCount: 0,
      newTotal: '18000.50',
      rows: [
        {
          row: 2,
          cells: ['2026-12-01', 'Kira', '18000.50', 'Ofis', 'Aylık', '2027-06'],
          skipped: false,
        },
      ],
    }),
  )
  const { user } = renderApp('/musteriler/ice-aktar')
  await user.upload(await input(), file())
  await user.click(press('Önizle'))
  expect((await screen.findAllByRole('row'))[1]).toHaveTextContent('2Ilgaz——0312sanayi, bayiYeni')

  // Another tab starts with nothing chosen.
  const tabs = screen.getByRole('navigation', { name: 'Aktarılacak kayıt' })
  await user.click(within(tabs).getByRole('link', { name: 'Giderler' }))
  expect((await input()).files).toHaveLength(0)
  await user.upload(await input(), file())
  await user.click(press('Önizle'))
  const table = await screen.findByRole('table', { name: 'Önizleme — ilk 1 satır' })
  expect(within(table).getAllByRole('row')[1]).toHaveTextContent(
    '201.12.2026KiraOfisAylık · son ay Haziran 2027₺18.000,50Yeni',
  )
})
