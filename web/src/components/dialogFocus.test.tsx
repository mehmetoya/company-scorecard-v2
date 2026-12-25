import { onlineManager } from '@tanstack/react-query'
import { act, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, delay, http } from 'msw'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

type User = ReturnType<typeof renderApp>['user']

const cases: {
  name: string
  path: string
  /** Buttons to press until the form is open. */
  open: (string | RegExp)[]
  fill?: (user: User) => Promise<void>
  submit: string
  endpoint: string
  method?: 'post' | 'put'
}[] = [
  {
    name: 'handing a quote over',
    path: '/teklifler?teklif=q-1',
    open: ['Sorumluyu değiştir'],
    fill: async (user) => {
      await screen.findByRole('option', { name: 'Can Toprak (Satış)' })
      await user.selectOptions(screen.getByLabelText('Yeni sorumlu'), 'u-5')
    },
    submit: 'Kaydet',
    endpoint: '*/api/quotes/:id/assign',
  },
  {
    name: 'closing a quote',
    path: '/teklifler?teklif=q-1',
    open: ['Sonuçlandır'],
    fill: (user) => user.click(screen.getByRole('radio', { name: 'Vazgeçildi' })),
    submit: 'Sonuçlandır',
    endpoint: '*/api/quotes/:id/close',
  },
  {
    name: 'cancelling a job',
    path: '/isler?is=j-2',
    open: ['İptal et'],
    submit: 'İşi iptal et',
    endpoint: '*/api/jobs/:id/cancel',
  },
  {
    name: 'ending a job',
    path: '/isler?is=j-3',
    open: ['Süresiz işi bitir'],
    submit: 'İşi bitir',
    endpoint: '*/api/jobs/:id/end',
  },
  {
    name: 'changing a role',
    path: '/ayarlar',
    open: ['Aslı Demir', 'Rolü değiştir'],
    fill: (user) => user.selectOptions(screen.getByLabelText('Yeni rol'), 'Finance'),
    submit: 'Kaydet',
    endpoint: '*/api/users/:id/role',
    method: 'put',
  },
  {
    name: 'closing a user',
    path: '/ayarlar',
    open: ['Aslı Demir', 'Aslı Demir kullanıcısını kapat'],
    submit: 'Kullanıcıyı kapat',
    endpoint: '*/api/users/:id/close',
  },
  {
    name: 'cancelling an invitation',
    path: '/ayarlar',
    open: ['Mert Ilgaz', 'Daveti iptal et'],
    submit: 'Daveti iptal et',
    endpoint: '*/api/users/:id/cancel-invitation',
  },
  {
    name: 'inviting a user',
    path: '/ayarlar',
    open: ['Davet et'],
    fill: async (user) => {
      await user.type(screen.getByLabelText('Ad soyad'), 'Yeni Kişi')
      await user.type(screen.getByLabelText('E-posta'), 'yeni@boreas.test')
      await user.selectOptions(screen.getByLabelText('Rol'), 'Sales')
    },
    submit: 'Davet bağlantısı oluştur',
    endpoint: '*/api/users',
  },
  {
    name: 'adding a category',
    path: '/giderler/yeni',
    open: ['Yeni kategori ekle'],
    fill: (user) => user.type(screen.getByLabelText('Kategori adı'), 'Kira farkı'),
    submit: 'Kategoriyi ekle',
    endpoint: '*/api/expense-categories',
  },
]

// B-25: a browser takes the focus from a button that becomes disabled (jsdom does not), so the button
// of a save that is under way stays enabled, says so with aria-disabled, and does nothing.
test.each(cases)('B-25: $name — a refused save leaves the focus on its button', async (c) => {
  signedInAs('Owner')
  const { user } = renderApp(c.path)
  for (const name of c.open) await user.click(await screen.findByRole('button', { name }))
  await c.fill?.(user)

  let sent = 0
  server.use(
    http[c.method ?? 'post'](c.endpoint, async () => {
      sent += 1
      await delay(60)
      return HttpResponse.json({ status: 500, traceId: 'iz-1' }, { status: 500 })
    }),
  )
  const scope = screen.queryByRole('dialog') ?? screen.getByRole('form')
  const submit = within(scope).getByRole('button', { name: c.submit })
  await user.click(submit)
  expect(submit).toBeEnabled()
  expect(submit).toHaveAttribute('aria-disabled', 'true')
  await user.click(submit)

  expect(await within(scope).findByRole('alert')).toBeInTheDocument()
  expect(submit).toHaveFocus()
  expect(submit).not.toHaveAttribute('aria-disabled')
  expect(sent).toBe(1)
})

// The dialog keeps the version it was opened with, so the page has to read the quote again.
test.each([
  {
    name: 'handing it over',
    trigger: 'Sorumluyu değiştir',
    submit: 'Kaydet',
    endpoint: '*/api/quotes/:id/assign',
    fill: cases[0]?.fill,
  },
  {
    name: 'closing it',
    trigger: 'Sonuçlandır',
    submit: 'Sonuçlandır',
    endpoint: '*/api/quotes/:id/close',
    fill: cases[1]?.fill,
  },
])('B-25: $name works on the second try after someone changed the quote', async (c) => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler?teklif=q-1')
  const trigger = await screen.findByRole('button', { name: c.trigger })
  const quote = backend.quotes.find((q) => q.id === 'q-1')
  if (!quote) throw new Error('no quote')
  quote.version += 1

  const save = async () => {
    await user.click(trigger)
    await c.fill?.(user)
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: c.submit }))
  }
  await save()
  expect(await within(screen.getByRole('dialog')).findByRole('alert')).toBeInTheDocument()
  await user.keyboard('{Escape}')
  await save()
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
})

test('B-25: a sent quote that changed meanwhile can be sent on the second try', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler?teklif=q-1')
  const send = await screen.findByRole('button', { name: 'Gönder' })
  const quote = backend.quotes.find((q) => q.id === 'q-1')
  if (!quote) throw new Error('no quote')
  quote.version += 1

  await user.click(send)
  expect(await screen.findByRole('alert')).toBeInTheDocument()
  expect(send).toHaveFocus()
  await user.click(send)
  // The button is gone with the state it was for: the panel's title keeps the place.
  await waitFor(() => expect(send).not.toBeInTheDocument())
  expect(screen.getByRole('heading', { name: 'TKF-2026-001 — revizyon zinciri' })).toHaveFocus()
})

test('B-25: when the opener is gone, closing the dialog puts the focus on the title', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler?teklif=q-1')
  await user.click(await screen.findByRole('button', { name: 'Sonuçlandır' }))
  await user.click(screen.getByRole('radio', { name: 'Vazgeçildi' }))
  const quote = backend.quotes.find((q) => q.id === 'q-1')
  if (!quote) throw new Error('no quote')
  quote.version += 1
  quote.status = 'Lost'
  await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Sonuçlandır' }))
  await waitFor(() =>
    expect(screen.getAllByRole('button', { name: 'Sonuçlandır' })).toHaveLength(1),
  )
  await user.keyboard('{Escape}')
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(screen.getByRole('heading', { name: 'TKF-2026-001 — revizyon zinciri' })).toHaveFocus()
})

test('B-25: when the opener is disabled meanwhile, closing the dialog puts the focus on the title', async () => {
  signedInAs('Owner')
  const job = backend.jobs.find((j) => j.number === 'İŞ-002' && j.endMonth === null)
  const { user } = renderApp(`/isler?is=${job?.id ?? ''}`)
  const line = job?.lines[0]
  if (!line) throw new Error('no line')
  job.lines = [{ ...line, status: 'Collected', collectedOn: '2026-12-01' }]
  const opener = await screen.findByRole('button', { name: 'İşi tamamla' })
  await user.click(opener)
  expect(screen.getByRole('dialog')).toBeInTheDocument()

  job.lines = [line]
  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await waitFor(() => expect(opener).toBeDisabled())
  await user.keyboard('{Escape}')
  expect(screen.getByRole('heading', { name: `${job.number} — gelir planı` })).toHaveFocus()
})

const changeQuote = (change: Partial<(typeof backend.quotes)[number]>) => {
  const quote = backend.quotes.find((q) => q.id === 'q-1')
  if (!quote) throw new Error('no quote')
  Object.assign(quote, change, { version: quote.version + 1 })
}

// The re-read after a refusal can take the focused button away, and the focus would fall to the body.
test('B-25: someone else sent the quote first — the focus goes to the title', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler?teklif=q-1')
  const send = await screen.findByRole('button', { name: 'Gönder' })
  changeQuote({ status: 'Sent' })
  await user.click(send)
  await waitFor(() => expect(send).not.toBeInTheDocument())
  await waitFor(() =>
    expect(screen.getByRole('heading', { name: 'TKF-2026-001 — revizyon zinciri' })).toHaveFocus(),
  )
  expect(screen.getByRole('alert')).toBeInTheDocument()
})

test('B-25: the quote was handed over meanwhile — the panel says so and keeps the focus', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/teklifler?teklif=q-1')
  await user.click(await screen.findByRole('button', { name: 'Sonuçlandır' }))
  await user.click(screen.getByRole('radio', { name: 'Vazgeçildi' }))
  backend.quotes = backend.quotes.filter((q) => q.id !== 'q-1')
  await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Sonuçlandır' }))
  const gone = await screen.findByText('Teklif bulunamadı.')
  expect(gone).toHaveAttribute('role', 'alert')
  await waitFor(() => expect(gone).toHaveFocus())
})

test('B-25: the job is gone after a refused cancellation — the panel keeps the focus', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/isler?is=j-2')
  await user.click(await screen.findByRole('button', { name: 'İptal et' }))
  backend.jobs = backend.jobs.filter((j) => j.id !== 'j-2')
  await user.click(screen.getByRole('button', { name: 'İşi iptal et' }))
  const gone = await screen.findByText('İş bulunamadı.')
  await waitFor(() => expect(gone).toHaveFocus())
})

test('B-25: someone else reopened the user first — the focus goes to the name', async () => {
  signedInAs('Owner')
  const user1 = backend.users.find((u) => u.displayName === 'Aslı Demir')
  if (!user1) throw new Error('no user')
  user1.status = 'Closed'
  const { user } = renderApp('/ayarlar')
  await user.click(await screen.findByRole('button', { name: 'Aslı Demir' }))
  const reopen = screen.getByRole('button', { name: 'Yeniden aç' })
  server.use(
    http.post('*/api/users/:id/reopen', () => {
      user1.status = 'Active'
      return HttpResponse.json(
        { status: 409, code: 'user_state', detail: 'Bu işlem yapılamaz.', traceId: 'iz-1' },
        { status: 409 },
      )
    }),
  )
  await user.click(reopen)
  await waitFor(() => expect(reopen).not.toBeInTheDocument())
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Aslı Demir' })).toHaveFocus())
})
