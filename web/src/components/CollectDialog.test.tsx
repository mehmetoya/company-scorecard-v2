import { onlineManager } from '@tanstack/react-query'
import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { strings } from '../strings.tr'
import { backend, overdueJobs } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

const date = () => screen.getByLabelText('Tahsil tarihi')
const amount = () => screen.getByLabelText('Tutar (₺)')
const note = () => screen.getByLabelText('Not (isteğe bağlı)')
const save = () => screen.getByRole('button', { name: 'Kaydet' })

/** Opens the dialog of İŞ-005's November line (₺10.000) from the collections list. */
async function openDialog() {
  signedInAs('Finance')
  backend.jobs = overdueJobs()
  const app = renderApp('/isler/tahsilat')
  const trigger = await screen.findByRole('button', {
    name: 'Tahsil edildi: İŞ-005, Kasım 2026, ₺10.000',
  })
  await app.user.click(trigger)
  return { ...app, trigger }
}

const collectCalls = () => backend.calls.filter((call) => call.startsWith('collect {'))

test('AC-1/S-3: the dialog names the line and starts with today and the whole amount', async () => {
  const { user, trigger } = await openDialog()

  const dialog = screen.getByRole('dialog', { name: 'Tahsil edildi işaretle' })
  expect(dialog).toHaveAccessibleDescription(
    'İŞ-005 · Saha Veri Toplama · Kasım 2026 satırı ₺10.000',
  )
  expect(date()).toHaveFocus()
  expect(date()).toHaveValue('2026-12-25')
  expect(amount()).toHaveValue('10.000,00')
  expect(amount()).toHaveAccessibleDescription(
    'Satırın tamamı. Daha azını yazarsanız satır bölünür.',
  )
  expect(screen.queryByText('Satır bölünecek')).not.toBeInTheDocument()

  await user.keyboard('{Escape}')
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(trigger).toHaveFocus()
})

test('AC-1: the whole line is sent as it is shown, with the note', async () => {
  const { user } = await openDialog()

  fireEvent.change(date(), { target: { value: '2026-12-03' } })
  await user.type(note(), '  Havale ')
  await user.click(save())

  await waitFor(() => {
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
  expect(collectCalls()).toEqual([
    'collect {"version":1,"collectedOn":"2026-12-03","amount":"10000.00","note":"Havale"}',
  ])
})

test('AC-2/S-4: a smaller amount previews the split to the kuruş', async () => {
  const { user } = await openDialog()

  await user.clear(amount())
  await user.type(amount(), '4.000,50')

  const preview = screen.getByText('Satır bölünecek').parentElement as HTMLElement
  expect(within(preview).getByText('Tahsil edilen').parentElement).toHaveTextContent('₺4.000,50')
  expect(
    within(preview).getByText('Kalan, Kasım 2026 ayında bekler').parentElement,
  ).toHaveTextContent('₺5.999,50')

  await user.click(save())
  await waitFor(() => {
    expect(collectCalls()).toEqual([
      'collect {"version":1,"collectedOn":"2026-12-25","amount":"4000.50","note":null}',
    ])
  })
})

test('AC-1/S-5: every wrong field is said at once, on the field, and nothing is sent', async () => {
  const { user } = await openDialog()

  fireEvent.change(date(), { target: { value: '2026-12-26' } })
  await user.clear(amount())
  await user.type(amount(), '10.000,01')
  fireEvent.change(note(), { target: { value: 'a'.repeat(501) } })
  await user.click(save())

  expect(screen.getByRole('alert')).toHaveTextContent('Tahsilat kaydedilmedi: 3 alan düzeltilmeli.')
  expect(date()).toBeInvalid()
  expect(date()).toHaveAccessibleDescription('Tahsil tarihi bugünden sonra olamaz.')
  expect(date()).toHaveFocus()
  expect(amount()).toBeInvalid()
  expect(amount()).toHaveAccessibleDescription('Tutar satırdan büyük olamaz; en çok ₺10.000.')
  expect(note()).toHaveAccessibleDescription('Not en çok 500 karakter olabilir.')
  expect(collectCalls()).toEqual([])

  // Correcting one field takes back its own error only.
  await user.clear(amount())
  await user.type(amount(), '4.000,50')
  expect(amount()).toBeValid()
  expect(date()).toBeInvalid()
  expect(screen.getByRole('alert')).toHaveTextContent('Tahsilat kaydedilmedi: 2 alan düzeltilmeli.')
})

test.each([
  ['0', "Tutar 0'dan büyük olmalı."],
  ['-5', "Tutar 0'dan büyük olmalı."],
  ['0.500', strings.jobForm.amountErrors.notNumber],
])('AC-1/S-5: the amount %s is refused on the field', async (typed, message) => {
  const { user } = await openDialog()

  await user.clear(amount())
  await user.type(amount(), typed)
  await user.click(save())

  expect(amount()).toHaveAccessibleDescription(message)
  expect(collectCalls()).toEqual([])
})

test('AC-1: what only the server refuses is said on its field', async () => {
  const { user } = await openDialog()
  server.use(
    http.post('*/api/jobs/:id/lines/:lineId/collect', () =>
      HttpResponse.json(
        { status: 400, errors: { collectedOn: ['Tahsil tarihi 2000 yılından önce olamaz.'] } },
        { status: 400 },
      ),
    ),
  )

  await user.click(save())

  await waitFor(() => {
    expect(date()).toHaveAccessibleDescription('Tahsil tarihi 2000 yılından önce olamaz.')
  })
  expect(save()).toBeEnabled()
})

test('AC-6: a job changed meanwhile is not collected; the dialog says why', async () => {
  const { user } = await openDialog()
  if (backend.jobs[1]) backend.jobs[1].version = 2

  await user.click(save())

  expect(
    await screen.findByText('İş bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(backend.jobs[1]?.lines.every((line) => line.status === 'Waiting')).toBe(true)
  expect(date()).toHaveFocus()

  // The lines were read again behind the dialog, so opening it anew needs no page reload.
  await user.click(screen.getByRole('button', { name: 'Vazgeç' }))
  await user.click(
    screen.getByRole('button', { name: 'Tahsil edildi: İŞ-005, Kasım 2026, ₺10.000' }),
  )
  await user.click(save())
  await waitFor(() => {
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
  expect(collectCalls().at(-1)).toContain('"version":2')
})

test('AC-6: lines read again behind the dialog do not slip a newer version in', async () => {
  const { user } = await openDialog()
  const job = backend.jobs.find((j) => j.id === 'j-5')
  if (!job) throw new Error('no job')
  job.version = 2
  job.customerTitle = 'Değişen müşteri'

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await screen.findByText('Değişen müşteri')
  await user.click(save())

  expect(
    await screen.findByText('İş bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(collectCalls()).toEqual([expect.stringContaining('"version":1')])
})

test('AC-1: collecting a line that is gone says so, not to try later', async () => {
  const { user } = await openDialog()
  server.use(
    http.post('*/api/jobs/:id/lines/:lineId/collect', () =>
      HttpResponse.json({ status: 404, code: 'not_found' }, { status: 404 }),
    ),
  )

  await user.click(save())

  expect(
    await screen.findByText('Satır bulunamadı; bu arada silinmiş olabilir.'),
  ).toBeInTheDocument()
})

test('a failed reread keeps the list, the dialog and what was typed', async () => {
  const { user } = await openDialog()
  await user.type(note(), 'Havale')
  let failed = 0
  server.use(
    http.get('*/api/collections', () => {
      failed += 1
      return HttpResponse.json({ status: 500 }, { status: 500 })
    }),
  )

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await waitFor(() => {
    expect(failed).toBe(1)
  })
  await act(() => new Promise((resolve) => setTimeout(resolve, 0)))

  expect(screen.getByRole('table', { name: 'Geciken satırlar' })).toBeInTheDocument()
  expect(note()).toHaveValue('Havale')
})
