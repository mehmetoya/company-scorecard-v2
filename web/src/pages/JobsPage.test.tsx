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

async function openJob(id: string, title: string) {
  const app = renderApp(`/isler?is=${id}`)
  const panel = await screen.findByRole('region', { name: title })
  return { ...app, panel: within(panel) }
}

test('AC-10/S-1: the list names every job with contract, allocation and status in words', async () => {
  signedInAs('Owner')
  renderApp('/isler')

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Aktif işler — 3 iş' }),
  ).toBeInTheDocument()
  const table = screen.getByRole('table', { name: 'İşler' })
  expect(
    within(table)
      .getAllByRole('columnheader')
      .map((h) => h.textContent),
  ).toEqual(['İş', 'Müşteri', 'Sözleşme tutarı', 'Dağıtım', 'Durum'])
  expect(texts(table)).toEqual([
    ['Web PortalıİŞ-004', 'Vega Lojistik', '₺100.000', 'Eşit taksit (3)', 'AKTİF'],
    ['Yıllık BakımİŞ-003', 'Doruk Gıda', '₺40.000 / ay', 'Aylık süresiz', 'AKTİF'],
    ['Kontrol Paneli YenilemeİŞ-002', 'Atlas Tekstil', '₺285.000', 'Tek seferlik', 'AKTİF'],
    ['Envanter DanışmanlığıİŞ-001', 'Atlas Tekstil', '₺90.000', 'Tek seferlik', 'İPTAL'],
  ])
  expect(screen.getByRole('link', { name: 'Yeni iş' })).toHaveAttribute('href', '/isler/yeni')
  expect(screen.getByText('Gelir planını görmek için listeden bir iş seçin.')).toBeInTheDocument()
})

test('AC-3, AC-6, AC-10/S-1: the selected job shows its plan to the kuruş; it cannot be completed yet', async () => {
  signedInAs('Owner')
  const { user, router } = renderApp('/isler')

  await user.click(await screen.findByRole('button', { name: 'Web Portalı' }))
  const panel = within(await screen.findByRole('region', { name: 'İŞ-004 — gelir planı' }))
  expect(router.state.location.search).toBe('?is=j-4')
  expect(
    panel.getByText(
      'Web Portalı · Vega Lojistik · TKF-2026-033 teklifinden · sözleşme tutarı ₺100.000',
    ),
  ).toBeInTheDocument()
  expect(texts(panel.getByRole('table', { name: 'Gelir planı satırları' }))).toEqual([
    ['Aralık 2026', '₺33.333,33', 'BEKLİYOR', 'Tahsil edildi'],
    ['Ocak 2027', '₺33.333,33', 'BEKLİYOR', 'Tahsil edildi'],
    ['Şubat 2027', '₺33.333,34', 'BEKLİYOR', 'Tahsil edildi'],
    ['Toplam', '₺100.000,00', ''],
  ])
  expect(panel.getByRole('link', { name: 'Planı düzenle' })).toHaveAttribute(
    'href',
    '/isler/j-4/plan',
  )
  const complete = panel.getByRole('button', { name: 'İşi tamamla' })
  expect(complete).toBeDisabled()
  expect(complete).toHaveAccessibleDescription('Bekleyen satır varken iş tamamlanamaz.')
  expect(panel.queryByRole('button', { name: 'Süresiz işi bitir' })).not.toBeInTheDocument()
})

test('S-1: the status filter and the search go to the server; nothing found is said in words', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/isler')

  await user.selectOptions(await screen.findByLabelText('Durum'), 'İptal')
  await waitFor(() => {
    expect(screen.queryByRole('button', { name: 'Web Portalı' })).not.toBeInTheDocument()
  })
  expect(screen.getByRole('button', { name: 'Envanter Danışmanlığı' })).toBeInTheDocument()
  expect(backend.calls).toContain('jobs?status=cancelled')

  await user.type(screen.getByLabelText('Ara'), 'yok')
  expect(await screen.findByText('Seçili süzgece ve aramaya uyan iş yok.')).toBeInTheDocument()
  expect(backend.calls).toContain('jobs?status=cancelled&q=yok')
})

test('AC-10/S-2: without a job the page says how one comes to be', async () => {
  signedInAs('Owner')
  backend.jobs = []
  renderApp('/isler')

  expect(await screen.findByRole('heading', { name: 'Henüz işiniz yok' })).toBeInTheDocument()
  expect(screen.getByRole('heading', { level: 1, name: 'İşler' })).toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'Yeni iş' })).toHaveAttribute('href', '/isler/yeni')
})

test.each(['Sales', 'Finance'] as const)(
  'AC-7/S-6: %s reads the list and the plan and sees no button that writes',
  async (role) => {
    signedInAs(role)
    const { panel } = await openJob('j-4', 'İŞ-004 — gelir planı')

    expect(screen.getByRole('table', { name: 'İşler' })).toBeInTheDocument()
    expect(panel.getByText('Gelir planını yalnız Sahip değiştirir.')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Yeni iş' })).not.toBeInTheDocument()
    for (const name of ['Planı düzenle', 'İşi tamamla', 'İptal et', 'Süresiz işi bitir']) {
      expect(panel.queryByRole('button', { name })).not.toBeInTheDocument()
      expect(panel.queryByRole('link', { name })).not.toBeInTheDocument()
    }
  },
)

test.each([
  ['Viewer', '/isler'],
  ['Sales', '/isler/yeni'],
  ['Finance', '/isler/j-4/plan'],
] as const)('AC-7: %s opening %s sees the no-access page', async (role, path) => {
  signedInAs(role)
  renderApp(path)

  expect(
    await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
  ).toBeInTheDocument()
  expect(backend.calls.some((c) => c.startsWith('jobs'))).toBe(false)
})

test('AC-10/S-7: a failed list shows the support code and can be tried again', async () => {
  signedInAs('Owner')
  server.use(
    http.get('*/api/jobs', () =>
      HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 }),
    ),
  )
  const { user } = renderApp('/isler')

  const alert = await screen.findByRole('alert')
  expect(within(alert).getByRole('heading', { name: 'İşler yüklenemedi' })).toBeInTheDocument()
  expect(within(alert).getByText(TRACE_ID)).toBeInTheDocument()

  server.resetHandlers()
  await user.click(within(alert).getByRole('button', { name: 'Tekrar dene' }))
  expect(await screen.findByRole('table', { name: 'İşler' })).toBeInTheDocument()
})

test('AC-4: an open-ended job is ended with a last month; later waiting lines leave the plan', async () => {
  signedInAs('Owner')
  const { panel, user } = await openJob('j-3', 'İŞ-003 — gelir planı')
  const table = () => panel.getByRole('table', { name: 'Gelir planı satırları' })
  expect(texts(table())).toHaveLength(14)
  expect(panel.getByRole('button', { name: 'İşi tamamla' })).toHaveAccessibleDescription(
    'Süresiz iş, son ayı seçilip bekleyen satırı kalmadan tamamlanamaz.',
  )

  const trigger = panel.getByRole('button', { name: 'Süresiz işi bitir' })
  await user.click(trigger)
  expect(screen.getByLabelText('Son ay')).toHaveFocus()
  await user.keyboard('{Escape}')
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(trigger).toHaveFocus()

  await user.click(trigger)
  const dialog = within(screen.getByRole('dialog', { name: 'Süresiz işi bitir' }))
  await user.selectOptions(dialog.getByLabelText('Son ay'), 'Ocak 2027')
  await user.click(dialog.getByRole('button', { name: 'İşi bitir' }))

  await waitFor(() => {
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
  expect(backend.calls).toContain('end {"version":1,"lastMonth":"2027-01"}')
  expect(texts(table())).toEqual([
    ['Aralık 2026', '₺40.000,00', 'BEKLİYOR', 'Tahsil edildi'],
    ['Ocak 2027', '₺40.000,00', 'BEKLİYOR', 'Tahsil edildi'],
    ['Toplam', '₺80.000,00', ''],
  ])
  expect(screen.getByRole('heading', { name: 'İŞ-003 — gelir planı' })).toHaveFocus()
  expect(panel.queryByRole('button', { name: 'Süresiz işi bitir' })).not.toBeInTheDocument()
  expect(await screen.findByText('Aylık · son ay Ocak 2027')).toBeInTheDocument()
})

test('AC-4: a last month the server refuses is said on the field', async () => {
  signedInAs('Owner')
  server.use(
    http.post('*/api/jobs/:id/end', () =>
      HttpResponse.json(
        { status: 400, errors: { lastMonth: ['Son ay ilk aydan önce olamaz.'] } },
        { status: 400 },
      ),
    ),
  )
  const { panel, user } = await openJob('j-3', 'İŞ-003 — gelir planı')

  await user.click(panel.getByRole('button', { name: 'Süresiz işi bitir' }))
  await user.click(screen.getByRole('button', { name: 'İşi bitir' }))
  await waitFor(() => {
    expect(screen.getByLabelText('Son ay')).toHaveAccessibleDescription(
      'Son ay ilk aydan önce olamaz.',
    )
  })
})

test('AC-6: cancelling asks first; the waiting lines stay to be seen and count nowhere', async () => {
  signedInAs('Owner')
  const { panel, user } = await openJob('j-4', 'İŞ-004 — gelir planı')

  const trigger = panel.getByRole('button', { name: 'İptal et' })
  await user.click(trigger)
  const dialog = within(screen.getByRole('dialog', { name: 'İşi iptal et' }))
  expect(dialog.getByRole('button', { name: 'Vazgeç' })).toHaveFocus()
  await user.click(dialog.getByRole('button', { name: 'Vazgeç' }))
  expect(trigger).toHaveFocus()
  expect(backend.calls.some((c) => c.startsWith('cancel'))).toBe(false)

  await user.click(trigger)
  await user.click(screen.getByRole('button', { name: 'İşi iptal et' }))

  expect(
    await panel.findByText('İptal edilen işin bekleyen satırları hiçbir toplama girmez.'),
  ).toBeInTheDocument()
  expect(backend.calls).toContain('cancel {"version":1}')
  expect(texts(panel.getByRole('table')).at(-1)).toEqual(['Toplam', '₺0,00', ''])
  expect(texts(panel.getByRole('table'))).toHaveLength(4)
  expect(screen.getByRole('heading', { name: 'İŞ-004 — gelir planı' })).toHaveFocus()
  expect(panel.queryByRole('link', { name: 'Planı düzenle' })).not.toBeInTheDocument()
})

test('AC-6: a job with every line collected is completed', async () => {
  signedInAs('Owner')
  backend.jobs[2]?.lines.forEach((line) => {
    line.status = 'Collected'
  })
  const { panel, user } = await openJob('j-2', 'İŞ-002 — gelir planı')
  expect(panel.getByText('TAHSİL EDİLDİ')).toBeInTheDocument()

  await user.click(panel.getByRole('button', { name: 'İşi tamamla' }))
  await user.click(screen.getByRole('button', { name: 'Tamamla' }))

  await waitFor(() => {
    expect(panel.queryByRole('button', { name: 'İşi tamamla' })).not.toBeInTheDocument()
  })
  expect(backend.jobs[2]?.status).toBe('Completed')
  expect(await screen.findByText('TAMAMLANDI')).toBeInTheDocument()
})

test('AC-9: a job changed meanwhile is not cancelled; the dialog says why', async () => {
  signedInAs('Owner')
  const { panel, user } = await openJob('j-4', 'İŞ-004 — gelir planı')
  if (backend.jobs[0]) backend.jobs[0].version = 2

  await user.click(panel.getByRole('button', { name: 'İptal et' }))
  await user.click(screen.getByRole('button', { name: 'İşi iptal et' }))

  expect(
    await screen.findByText('İş bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(backend.jobs[0]?.status).toBe('Active')
})

// Review round 1, M-1: what the owner confirms is the job the dialog opened with.
test.each([
  ['cancel', 'j-4', 'İŞ-004 — gelir planı', 'İptal et', 'İşi iptal et', '{"version":1}'],
  ['complete', 'j-2', 'İŞ-002 — gelir planı', 'İşi tamamla', 'Tamamla', '{"version":1}'],
  [
    'end',
    'j-3',
    'İŞ-003 — gelir planı',
    'Süresiz işi bitir',
    'İşi bitir',
    '{"version":1,"lastMonth":"2026-12"}',
  ],
])(
  'AC-9: a job read again while the %s dialog is open is refused with the version it opened with',
  async (call, id, panelTitle, trigger, confirm, body) => {
    signedInAs('Owner')
    const job = backend.jobs.find((j) => j.id === id)
    if (!job) throw new Error('no job')
    if (call === 'complete')
      job.lines.forEach((line) => {
        line.status = 'Collected'
      })
    const { panel, user } = await openJob(id, panelTitle)
    await user.click(panel.getByRole('button', { name: trigger }))
    job.version = 2
    job.title = 'Değişen iş'

    act(() => onlineManager.setOnline(false))
    act(() => onlineManager.setOnline(true))
    await panel.findByText(/^Değişen iş · /)
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: confirm }))

    expect(
      await screen.findByText('İş bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
    ).toBeInTheDocument()
    expect(backend.calls.filter((c) => c.startsWith(`${call} `))).toEqual([`${call} ${body}`])
    expect(job.status).toBe('Active')
  },
)

test('AC-10: when the refetches after a reconnect fail, the open dialog keeps the chosen month', async () => {
  signedInAs('Owner')
  const { panel, user } = await openJob('j-3', 'İŞ-003 — gelir planı')
  await user.click(panel.getByRole('button', { name: 'Süresiz işi bitir' }))
  await user.selectOptions(screen.getByLabelText('Son ay'), 'Mart 2027')
  const refused: string[] = []
  const refuse = ({ request }: { request: Request }) => {
    refused.push(new URL(request.url).pathname)
    return HttpResponse.json({ status: 503 }, { status: 503 })
  }
  server.use(http.get('*/api/jobs', refuse), http.get('*/api/jobs/:id', refuse))

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await waitFor(() => {
    expect(refused.sort()).toEqual(['/api/jobs', '/api/jobs/j-3'])
  })
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)))

  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  expect(screen.getByLabelText('Son ay')).toHaveDisplayValue('Mart 2027')
  await user.click(screen.getByRole('button', { name: 'İşi bitir' }))
  await waitFor(() => {
    expect(backend.calls).toContain('end {"version":1,"lastMonth":"2027-03"}')
  })
})

// Review round 2, L-2: 403 and 404 are answers, not faults of the network.
test('AC-9: a job that is gone when it is read again leaves the panel, with its buttons', async () => {
  signedInAs('Owner')
  await openJob('j-3', 'İŞ-003 — gelir planı')
  server.use(http.get('*/api/jobs/:id', () => HttpResponse.json({ status: 404 }, { status: 404 })))

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))

  expect(await screen.findByText('İş bulunamadı.')).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Süresiz işi bitir' })).not.toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'İşi iptal et' })).not.toBeInTheDocument()
})

test('AC-9: a list the server refuses on a later read does not stay on the screen', async () => {
  signedInAs('Owner')
  renderApp('/isler')
  await screen.findByRole('table', { name: 'İşler' })
  server.use(
    http.get('*/api/jobs', () =>
      HttpResponse.json({ status: 403, traceId: TRACE_ID }, { status: 403 }),
    ),
  )

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))

  expect(await screen.findByRole('alert')).toHaveTextContent(TRACE_ID)
  expect(screen.queryByRole('table', { name: 'İşler' })).not.toBeInTheDocument()
})

// Spec 0006: collecting in the job's plan.
test('0006 AC-2, AC-5/S-6: a line is collected in part from the plan and undone after a question', async () => {
  signedInAs('Finance')
  backend.jobs = overdueJobs()
  const { panel, user } = await openJob('j-5', 'İŞ-005 — gelir planı')
  const table = () => panel.getByRole('table', { name: 'Gelir planı satırları' })
  expect(texts(table())).toEqual([
    ['Kasım 2026', '₺10.000,00', 'GECİKTİ25 gün gecikti', 'Tahsil edildi'],
    ['Aralık 2026', '₺10.000,00', 'BEKLİYOR', 'Tahsil edildi'],
    ['Toplam', '₺20.000,00', ''],
  ])

  await user.click(panel.getByRole('button', { name: 'Tahsil edildi: Kasım 2026, ₺10.000,00' }))
  await user.clear(screen.getByLabelText('Tutar (₺)'))
  await user.type(screen.getByLabelText('Tutar (₺)'), '4.000,50')
  await user.click(screen.getByRole('button', { name: 'Kaydet' }))

  await waitFor(() => {
    expect(texts(table())).toEqual([
      [
        'Kasım 2026',
        '₺4.000,50',
        'TAHSİL EDİLDİ25.12.2026 · ' + (backend.signedIn?.displayName ?? ''),
        'Geri al',
      ],
      ['Kasım 2026Bölünen satırın kalanı', '₺5.999,50', 'GECİKTİ25 gün gecikti', 'Tahsil edildi'],
      ['Aralık 2026', '₺10.000,00', 'BEKLİYOR', 'Tahsil edildi'],
      ['Toplam', '₺20.000,00', ''],
    ])
  })
  expect(screen.getByRole('heading', { name: 'İŞ-005 — gelir planı' })).toHaveFocus()
  expect(panel.getByText(/Bölünmüş satırlar birleştirilmez/)).toBeInTheDocument()

  const undo = panel.getByRole('button', { name: 'Geri al: Kasım 2026, ₺4.000,50' })
  await user.click(undo)
  const dialog = within(screen.getByRole('dialog', { name: 'Tahsilatı geri al' }))
  await user.click(dialog.getByRole('button', { name: 'Vazgeç' }))
  expect(undo).toHaveFocus()
  expect(backend.calls.some((call) => call.startsWith('undo'))).toBe(false)

  await user.click(undo)
  await user.click(screen.getByRole('button', { name: 'Tahsilatı geri al' }))
  await waitFor(() => {
    expect(texts(table())).toEqual([
      ['Kasım 2026', '₺4.000,50', 'GECİKTİ25 gün gecikti', 'Tahsil edildi'],
      ['Kasım 2026Bölünen satırın kalanı', '₺5.999,50', 'GECİKTİ25 gün gecikti', 'Tahsil edildi'],
      ['Aralık 2026', '₺10.000,00', 'BEKLİYOR', 'Tahsil edildi'],
      ['Toplam', '₺20.000,00', ''],
    ])
  })
  expect(backend.calls).toContain('undo {"version":2}')
})

test('0006 AC-5, AC-7: Sales, and anyone on a closed job, cannot collect or undo in the plan', async () => {
  backend.jobs = overdueJobs()
  signedInAs('Sales')
  const sales = await openJob('j-5', 'İŞ-005 — gelir planı')
  expect(sales.panel.getByText('GECİKTİ')).toBeInTheDocument()
  expect(sales.panel.queryByRole('button')).not.toBeInTheDocument()
  sales.unmount()

  const line = backend.jobs[0]?.lines[0]
  if (backend.jobs[0] && line) {
    backend.jobs[0].status = 'Completed'
    Object.assign(line, { status: 'Collected', daysOverdue: 0, collectedOn: '2026-12-01' })
  }
  signedInAs('Owner')
  const owner = await openJob('j-6', 'İŞ-006 — gelir planı')
  expect(owner.panel.getByText('01.12.2026 · —')).toBeInTheDocument()
  expect(owner.panel.queryByRole('button')).not.toBeInTheDocument()
})

/** Reads everything again, as TanStack Query does when the network comes back. */
const reconnect = () => {
  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
}

test.each([
  ['collect', 'Tahsil edildi: Kasım 2026, ₺10.000,00', 'Kaydet', '"version":1'],
  ['undo', 'Geri al: Kasım 2026, ₺10.000,00', 'Tahsilatı geri al', '{"version":1}'],
])(
  '0006 AC-6: a job read again while the %s dialog is open is refused with the version it opened with',
  async (call, trigger, confirm, body) => {
    signedInAs('Finance')
    backend.jobs = overdueJobs()
    const job = backend.jobs.find((j) => j.id === 'j-5')
    if (!job?.lines[0]) throw new Error('no job')
    if (call === 'undo')
      Object.assign(job.lines[0], { status: 'Collected', collectedOn: '2026-12-01' })
    const before = job.lines[0].status
    const { panel, user } = await openJob('j-5', 'İŞ-005 — gelir planı')
    await user.click(panel.getByRole('button', { name: trigger }))
    job.version = 2
    job.title = 'Değişen iş'

    reconnect()
    await panel.findByText(/^Değişen iş · /)
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: confirm }))

    expect(
      await screen.findByText('İş bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
    ).toBeInTheDocument()
    expect(backend.calls.filter((c) => c.startsWith(`${call} `))).toEqual([
      expect.stringContaining(body),
    ])
    expect(job.lines[0].status).toBe(before)
  },
)

test('0006 AC-5: undoing a line that is gone says so, not to try later', async () => {
  signedInAs('Finance')
  backend.jobs = overdueJobs()
  const line = backend.jobs.find((j) => j.id === 'j-5')?.lines[0]
  if (line) Object.assign(line, { status: 'Collected', collectedOn: '2026-12-01' })
  server.use(
    http.post('*/api/jobs/:id/lines/:lineId/undo-collection', () =>
      HttpResponse.json({ status: 404, code: 'not_found', traceId: TRACE_ID }, { status: 404 }),
    ),
  )
  const { panel, user } = await openJob('j-5', 'İŞ-005 — gelir planı')
  await user.click(panel.getByRole('button', { name: 'Geri al: Kasım 2026, ₺10.000,00' }))
  await user.click(screen.getByRole('button', { name: 'Tahsilatı geri al' }))

  expect(
    await screen.findByText('Satır bulunamadı; bu arada silinmiş olabilir.'),
  ).toBeInTheDocument()
})

test('0006: a failed reread of the plan keeps the open dialog and what was typed', async () => {
  signedInAs('Finance')
  backend.jobs = overdueJobs()
  const { panel, user } = await openJob('j-5', 'İŞ-005 — gelir planı')
  await user.click(panel.getByRole('button', { name: 'Tahsil edildi: Kasım 2026, ₺10.000,00' }))
  await user.type(screen.getByLabelText('Not (isteğe bağlı)'), 'Havale')
  const failed: string[] = []
  const broken = ({ request }: { request: Request }) => {
    failed.push(new URL(request.url).pathname)
    return HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 })
  }
  server.use(http.get('*/api/jobs', broken), http.get('*/api/jobs/:id', broken))

  reconnect()
  await waitFor(() => {
    expect(failed.toSorted()).toEqual(['/api/jobs', '/api/jobs/j-5'])
  })
  await user.click(screen.getByRole('button', { name: 'Kaydet' }))

  await waitFor(() => {
    expect(backend.calls.filter((c) => c.startsWith('collect '))).toEqual([
      expect.stringContaining('"note":"Havale"'),
    ])
  })
})
