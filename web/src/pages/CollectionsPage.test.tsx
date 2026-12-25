import { onlineManager } from '@tanstack/react-query'
import { act, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { TRACE_ID, backend, overdueJobs } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

const texts = (table: HTMLElement) =>
  Array.from(table.querySelectorAll('tbody tr, tfoot tr')).map((row) =>
    Array.from(row.children).map((cell) => cell.textContent),
  )

test('AC-9/S-1: the overdue lines of every job, their days and their total', async () => {
  signedInAs('Finance')
  backend.jobs = [...overdueJobs(), ...backend.jobs]
  renderApp('/isler/tahsilat')

  expect(
    await screen.findByRole('heading', {
      level: 1,
      name: 'Tahsilat — geciken ₺70.000, 2 satır',
    }),
  ).toBeInTheDocument()
  const table = screen.getByRole('table', { name: 'Geciken satırlar' })
  expect(
    within(table)
      .getAllByRole('columnheader')
      .map((h) => h.textContent),
  ).toEqual(['İş', 'Müşteri', 'Planlanan ay', 'Tutar', 'Durum', 'İşlem'])
  expect(texts(table)).toEqual([
    [
      'Barkod EntegrasyonuİŞ-006',
      'Atlas Tekstil',
      'Ekim 2026',
      '₺60.000',
      'GECİKTİ55 gün gecikti',
      'Tahsil edildi',
    ],
    [
      'Saha Veri ToplamaİŞ-005',
      'Meridyen Tarım',
      'Kasım 2026',
      '₺10.000',
      'GECİKTİ25 gün gecikti',
      'Tahsil edildi',
    ],
    ['Toplam (2 satır)', '₺70.000', ''],
  ])
  expect(within(table).getByRole('link', { name: 'Saha Veri Toplama' })).toHaveAttribute(
    'href',
    '/isler?is=j-5',
  )
  const tabs = within(screen.getByRole('navigation', { name: 'İşler ve Gelir görünümleri' }))
  expect(tabs.getByRole('link', { name: 'Tahsilat' })).toHaveAttribute('aria-current', 'page')
  expect(tabs.getByRole('link', { name: 'İşler' })).toHaveAttribute('href', '/isler')
})

test('AC-9: each filter asks for its own lines and shows their total', async () => {
  signedInAs('Owner')
  backend.jobs = overdueJobs()
  const { user, router } = renderApp('/isler/tahsilat')
  await screen.findByRole('table', { name: 'Geciken satırlar' })

  await user.click(screen.getByRole('button', { name: 'Bu ay' }))
  expect(
    await screen.findByRole('heading', { name: 'Tahsilat — bu ay beklenen ₺10.000, 1 satır' }),
  ).toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Bu ay' })).toHaveAttribute('aria-pressed', 'true')
  expect(screen.getByRole('button', { name: 'Geciken' })).toHaveAttribute('aria-pressed', 'false')
  expect(router.state.location.search).toBe('?gorunum=bu-ay')

  await user.click(screen.getByRole('button', { name: 'Gelecek' }))
  expect(
    await screen.findByRole('heading', { name: 'Gelecek aylarda beklenen satır yok' }),
  ).toBeInTheDocument()

  await user.click(screen.getByRole('button', { name: 'Tahsil edilen' }))
  expect(
    await screen.findByRole('heading', { name: 'Tahsil edilen satır yok' }),
  ).toBeInTheDocument()
  expect(backend.calls.filter((call) => call.startsWith('collections'))).toEqual([
    'collections overdue',
    'collections thisMonth',
    'collections upcoming',
    'collections collected',
  ])
})

test('AC-9/S-2: a filter without lines says so and what to choose', async () => {
  signedInAs('Finance')
  renderApp('/isler/tahsilat')

  expect(await screen.findByRole('heading', { name: 'Geciken satır yok' })).toBeInTheDocument()
  expect(
    screen.getByRole('heading', { level: 1, name: 'Tahsilat — geciken ₺0, 0 satır' }),
  ).toBeInTheDocument()
  expect(screen.getByText(/“Bu ay” ya da “Gelecek” süzgecini seçin/)).toBeInTheDocument()
  expect(screen.queryByRole('table')).not.toBeInTheDocument()
})

test('AC-1, AC-9: a collected line leaves the overdue list and is found under Tahsil edilen', async () => {
  signedInAs('Finance')
  backend.jobs = overdueJobs()
  const { user } = renderApp('/isler/tahsilat')

  await user.click(
    await screen.findByRole('button', { name: 'Tahsil edildi: İŞ-006, Ekim 2026, ₺60.000' }),
  )
  await user.type(screen.getByLabelText('Not (isteğe bağlı)'), 'Havale')
  await user.click(screen.getByRole('button', { name: 'Kaydet' }))

  const heading = await screen.findByRole('heading', {
    name: 'Tahsilat — geciken ₺10.000, 1 satır',
  })
  expect(heading).toHaveFocus()
  expect(screen.getByText('İŞ-006: ₺60.000 tahsil edildi.').parentElement).toHaveAttribute(
    'role',
    'status',
  )
  expect(screen.queryByText('Barkod Entegrasyonu')).not.toBeInTheDocument()

  await user.click(screen.getByRole('button', { name: 'Tahsil edilen' }))
  const table = await screen.findByRole('table', { name: 'Tahsil edilen satırlar' })
  expect(within(table).getByText('TAHSİL EDİLDİ')).toBeInTheDocument()
  expect(within(table).getByText('Havale')).toBeInTheDocument()
  expect(
    within(table).getByText(`25.12.2026 · ${backend.signedIn?.displayName ?? ''}`),
  ).toBeInTheDocument()
  expect(within(table).queryByRole('button')).not.toBeInTheDocument()
})

test('AC-7/S-7: Sales reads the lines and is told who collects', async () => {
  signedInAs('Sales')
  backend.jobs = overdueJobs()
  renderApp('/isler/tahsilat')

  const table = await screen.findByRole('table', { name: 'Geciken satırlar' })
  expect(within(table).queryByRole('button')).not.toBeInTheDocument()
  expect(within(table).queryByRole('columnheader', { name: 'İşlem' })).not.toBeInTheDocument()
  expect(screen.getByText('Tahsilatı yalnız Sahip ve Finans işaretler.')).toBeInTheDocument()
})

test('AC-7: a viewer sees the no-access page', async () => {
  signedInAs('Viewer')
  renderApp('/isler/tahsilat')

  expect(
    await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
  ).toBeInTheDocument()
  expect(backend.calls.some((call) => call.startsWith('collections'))).toBe(false)
})

test('a failed list shows the support code and can be tried again', async () => {
  signedInAs('Finance')
  server.use(
    http.get('*/api/collections', () =>
      HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 }),
    ),
  )
  const { user } = renderApp('/isler/tahsilat')

  const alert = await screen.findByRole('alert')
  expect(within(alert).getByRole('heading', { name: 'Tahsilat yüklenemedi' })).toBeInTheDocument()
  expect(within(alert).getByText(TRACE_ID)).toBeInTheDocument()

  server.resetHandlers()
  await user.click(within(alert).getByRole('button', { name: 'Tekrar dene' }))
  await waitFor(() => {
    expect(screen.getByRole('heading', { name: 'Geciken satır yok' })).toBeInTheDocument()
  })
})

test('Back to another filter closes the dialog, and it does not come back with Forward', async () => {
  signedInAs('Finance')
  backend.jobs = overdueJobs()
  const { user, router } = renderApp('/isler/tahsilat')
  await screen.findByRole('table', { name: 'Geciken satırlar' })
  await user.click(screen.getByRole('button', { name: 'Bu ay' }))
  const collect = { name: 'Tahsil edildi: İŞ-005, Aralık 2026, ₺10.000' }
  await user.click(await screen.findByRole('button', collect))
  expect(screen.getByRole('dialog')).toBeInTheDocument()

  await act(() => router.navigate(-1))
  expect(await screen.findByRole('table', { name: 'Geciken satırlar' })).toBeInTheDocument()
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()

  await act(() => router.navigate(1))
  expect(await screen.findByRole('button', collect)).toBeInTheDocument()
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
})

test('a list the server refuses on a later read does not stay on the screen, nor its dialog', async () => {
  signedInAs('Finance')
  backend.jobs = overdueJobs()
  const { user } = renderApp('/isler/tahsilat')
  await user.click(
    await screen.findByRole('button', { name: 'Tahsil edildi: İŞ-005, Kasım 2026, ₺10.000' }),
  )
  server.use(
    http.get('*/api/collections', () =>
      HttpResponse.json({ status: 403, traceId: TRACE_ID }, { status: 403 }),
    ),
  )

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))

  expect(await screen.findByRole('alert')).toHaveTextContent(TRACE_ID)
  expect(screen.queryByRole('table', { name: 'Geciken satırlar' })).not.toBeInTheDocument()
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
})
