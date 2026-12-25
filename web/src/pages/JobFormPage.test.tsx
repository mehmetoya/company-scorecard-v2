import { screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

async function openForm() {
  signedInAs('Owner')
  const app = renderApp('/isler/yeni')
  await screen.findByRole('group', { name: 'Kaynak' })
  return app
}

test('AC-7, R-3: a job is opened from a won quote without one', async () => {
  const { user, router } = await openForm()

  expect(screen.getByRole('radio', { name: 'Kazanılmış tekliften' })).toBeChecked()
  expect(screen.queryByLabelText('Müşteri')).not.toBeInTheDocument()
  await user.selectOptions(
    screen.getByLabelText('Teklif'),
    'TKF-2026-030 · Silo İzleme · Doruk Gıda · ₺250.000',
  )
  await user.click(screen.getByRole('button', { name: 'İşi kaydet' }))

  expect(await screen.findByRole('region', { name: 'İŞ-005 — gelir planı' })).toBeInTheDocument()
  expect(router.state.location.pathname + router.state.location.search).toBe('/isler?is=j-5')
  expect(backend.calls).toContain(
    'job-create {"quoteId":"q-30","plan":{"kind":"OneTime","firstMonth":"2026-12","installments":null,"lastMonth":null}}',
  )
})

test('AC-3, AC-10/S-3: wrong fields are counted, marked and explained; nothing is sent', async () => {
  const { user } = await openForm()

  await user.click(screen.getByRole('radio', { name: 'Teklifsiz' }))
  await user.selectOptions(await screen.findByLabelText('Müşteri'), 'Doruk Gıda')
  await user.type(screen.getByLabelText('Sözleşme tutarı (₺, KDV hariç)'), '120.000')
  await user.click(screen.getByRole('radio', { name: 'Eşit taksit — ardışık aylar' }))
  await user.type(screen.getByLabelText('Taksit sayısı'), '1')
  await user.click(screen.getByRole('button', { name: 'İşi kaydet' }))

  expect(screen.getByRole('alert')).toHaveTextContent('İş kaydedilmedi: 2 alan düzeltilmeli.')
  expect(screen.getByLabelText('Başlık')).toHaveAttribute('aria-invalid', 'true')
  expect(screen.getByLabelText('Başlık')).toHaveAccessibleDescription('Başlık girin.')
  expect(screen.getByLabelText('Taksit sayısı')).toHaveAccessibleDescription(
    'Taksit sayısı 2 ile 60 arasında olmalı.',
  )
  expect(backend.calls.some((c) => c.startsWith('job-create'))).toBe(false)
})

test('R-3: a direct job takes an amount with kuruş and shows its plan', async () => {
  const { user } = await openForm()

  await user.click(screen.getByRole('radio', { name: 'Teklifsiz' }))
  await user.selectOptions(await screen.findByLabelText('Müşteri'), 'Doruk Gıda')
  await user.type(screen.getByLabelText('Başlık'), ' Pano Bakımı ')
  await user.type(screen.getByLabelText('Sözleşme tutarı (₺, KDV hariç)'), '100.000,01')
  await user.click(screen.getByRole('radio', { name: 'Eşit taksit — ardışık aylar' }))
  await user.type(screen.getByLabelText('Taksit sayısı'), '2')
  await user.selectOptions(screen.getByLabelText('İlk ay'), 'Ocak 2027')
  await user.click(screen.getByRole('button', { name: 'İşi kaydet' }))

  const panel = within(await screen.findByRole('region', { name: 'İŞ-005 — gelir planı' }))
  expect(backend.calls).toContain(
    'job-create {"customerId":"c-2","title":"Pano Bakımı","amount":"100000.01","plan":{"kind":"Installments","firstMonth":"2027-01","installments":2,"lastMonth":null}}',
  )
  expect(panel.getByText('₺50.000,00')).toBeInTheDocument()
  expect(panel.getByText('₺50.000,01')).toBeInTheDocument()
})

test('AC-3: a last month before the first is refused; open-ended asks for the monthly amount', async () => {
  const { user } = await openForm()

  await user.click(screen.getByRole('radio', { name: /^Aylık bitişli/ }))
  await user.selectOptions(screen.getByLabelText('Son ay'), 'Ocak 2027')
  await user.selectOptions(screen.getByLabelText('İlk ay'), 'Mart 2027')
  await user.selectOptions(screen.getByLabelText('Teklif'), 'q-30')
  await user.click(screen.getByRole('button', { name: 'İşi kaydet' }))
  expect(screen.getByLabelText('Son ay')).toHaveAccessibleDescription(
    'Son ay ilk aydan önce olamaz.',
  )

  await user.click(screen.getByRole('radio', { name: 'Teklifsiz' }))
  await user.click(screen.getByRole('radio', { name: /^Aylık süresiz/ }))
  expect(screen.getByLabelText('Aylık tutar (₺, KDV hariç)')).toBeInTheDocument()
  expect(screen.queryByLabelText('Son ay')).not.toBeInTheDocument()
})

test('AC-2: a quote whose job was opened meanwhile is refused with the reason', async () => {
  server.use(
    http.post('*/api/jobs', () =>
      HttpResponse.json(
        { status: 409, code: 'job_exists', detail: 'Bu teklifin işi zaten açılmış.' },
        { status: 409 },
      ),
    ),
  )
  const { user } = await openForm()

  await user.selectOptions(screen.getByLabelText('Teklif'), 'q-30')
  await user.click(screen.getByRole('button', { name: 'İşi kaydet' }))
  await waitFor(() => {
    expect(screen.getByRole('alert')).toHaveTextContent('Bu teklifin işi zaten açılmış.')
  })
})

test('R-3: with no won quote left, the form starts without one', async () => {
  backend.openableQuotes = []
  await openForm()

  expect(screen.getByRole('radio', { name: 'Teklifsiz' })).toBeChecked()
  const fromQuote = screen.getByRole('radio', { name: 'Kazanılmış tekliften' })
  expect(fromQuote).toBeDisabled()
  expect(fromQuote).toHaveAccessibleDescription('İşi açılmamış kazanılmış teklif yok.')
})

// Review round 1, L-2: an empty list would read as "no customers".
test('R-3: a customer list that cannot be loaded says so under the field', async () => {
  server.use(http.get('*/api/customers', () => HttpResponse.json({ status: 500 }, { status: 500 })))
  const { user } = await openForm()

  await user.click(screen.getByRole('radio', { name: 'Teklifsiz' }))
  const customer = screen.getByLabelText('Müşteri')
  await waitFor(() => {
    expect(customer).toHaveAccessibleDescription('Müşteriler yüklenemedi; sayfayı yenileyin.')
  })

  await user.click(screen.getByRole('button', { name: 'İşi kaydet' }))
  expect(customer).toHaveAccessibleDescription(
    'Müşteri seçin. Müşteriler yüklenemedi; sayfayı yenileyin.',
  )
})

test('AC-3/S-3: a changed allocation drops the errors of the one before and keeps the others', async () => {
  const { user } = await openForm()
  await user.click(screen.getByRole('radio', { name: 'Teklifsiz' }))
  await user.selectOptions(await screen.findByLabelText('Müşteri'), 'Doruk Gıda')
  await user.type(screen.getByLabelText('Sözleşme tutarı (₺, KDV hariç)'), '120.000')
  await user.click(screen.getByRole('radio', { name: 'Eşit taksit — ardışık aylar' }))
  await user.click(screen.getByRole('button', { name: 'İşi kaydet' }))
  expect(screen.getByRole('alert')).toHaveTextContent('İş kaydedilmedi: 2 alan düzeltilmeli.')

  await user.type(screen.getByLabelText('Taksit sayısı'), '3')
  expect(screen.getByLabelText('Taksit sayısı')).not.toHaveAttribute('aria-invalid')
  expect(screen.getByRole('alert')).toHaveTextContent('İş kaydedilmedi: 1 alan düzeltilmeli.')
  expect(screen.getByLabelText('Başlık')).toHaveAccessibleDescription('Başlık girin.')
})
