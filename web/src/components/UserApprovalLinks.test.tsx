import { screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { backend, TRACE_ID } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

// B-45: a user who leaves still knows the customer links they made. The Owner sees and ends them.
const linkedBy = (name: string, ...ids: string[]) =>
  ids.map((id) => {
    const quote = backend.quotes.find((q) => q.id === id)
    if (!quote) throw new Error(`${id} missing`)
    quote.status = 'Sent'
    quote.approvalLink = {
      createdByName: name,
      createdAt: '2026-12-25T13:05:00Z',
      expiresAt: '2027-01-15T13:05:00Z',
    }
    return quote.number
  })

async function openUser(person: string) {
  signedInAs('Owner')
  const app = renderApp('/ayarlar')
  await app.user.click(await screen.findByRole('button', { name: person }))
  return { ...app, panel: within(screen.getByRole('region', { name: person })) }
}

const title = 'Etkin müşteri bağlantıları'

test('B-45: a closed user’s links are listed and ended one by one', async () => {
  const [first, second] = linkedBy('Can Toprak', 'q-1', 'q-2')
  const { panel, user } = await openUser('Can Toprak')

  const list = await panel.findByRole('list', { name: title })
  const items = within(list).getAllByRole('listitem')
  expect(items).toHaveLength(2)
  expect(items[0]).toHaveTextContent(`${first} · Depo Otomasyon`)
  expect(items[0]).toHaveTextContent('Vega Lojistik')
  expect(items[0]).toHaveTextContent('15.01.2027')

  await user.click(panel.getByRole('button', { name: `${first} müşteri bağlantısını iptal et` }))
  expect(await panel.findByText(`${first} müşteri bağlantısı iptal edildi.`)).toHaveFocus()
  expect(backend.calls).toContain('link-revoke q-1')
  await waitFor(() => {
    expect(within(list).getAllByRole('listitem')).toHaveLength(1)
  })

  await user.click(panel.getByRole('button', { name: `${second} müşteri bağlantısını iptal et` }))
  expect(await panel.findByText(`${second} müşteri bağlantısı iptal edildi.`)).toHaveFocus()
  await waitFor(() => {
    expect(panel.queryByRole('list', { name: title })).not.toBeInTheDocument()
  })
})

test('B-45: a user without links has no such section', async () => {
  linkedBy('Can Toprak', 'q-1')
  const answered = vi.fn()
  server.use(
    http.get('*/api/users/:id/approval-links', () => {
      answered()
    }),
  )
  const { panel } = await openUser('Aslı Demir')

  await waitFor(() => {
    expect(answered).toHaveBeenCalled()
  })
  expect(panel.queryByText(title)).not.toBeInTheDocument()
})

test('B-45: a list that cannot be read is said, and read again', async () => {
  linkedBy('Aslı Demir', 'q-1')
  let failing = true
  server.use(
    http.get('*/api/users/:id/approval-links', () =>
      failing ? HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 }) : undefined,
    ),
  )
  const { panel, user } = await openUser('Aslı Demir')

  expect(await panel.findByRole('alert')).toHaveTextContent('Müşteri bağlantıları yüklenemedi.')
  failing = false
  await user.click(panel.getByRole('button', { name: 'Tekrar dene' }))
  expect(await panel.findByRole('list', { name: title })).toBeInTheDocument()
  expect(panel.queryByRole('alert')).not.toBeInTheDocument()
})

test('B-45: a link that cannot be ended stays, with the reason', async () => {
  linkedBy('Aslı Demir', 'q-1')
  const sent = vi.fn()
  server.use(
    http.post('*/api/quotes/:id/approval-link/revoke', async ({ request }) => {
      sent(await request.json())
      return HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 })
    }),
  )
  const { panel, user } = await openUser('Aslı Demir')

  const button = await panel.findByRole('button', { name: /müşteri bağlantısını iptal et$/ })
  await user.click(button)
  expect(await panel.findByRole('alert')).toHaveTextContent(
    'Bağlantı iptal edilemedi. Tekrar deneyin.',
  )
  // The listed link and no other: a colleague may have replaced it meanwhile.
  expect(sent).toHaveBeenCalledWith({ linkId: 'link-q-1' })
  expect(button).toHaveFocus()
})

test.each([
  ['Aslı Demir kullanıcısını kapat', 'Aslı Demir kapatılsın mı?'],
  ['Rolü değiştir', 'Rolü değiştir'],
])('B-45: "%s" says that the links work on', async (trigger, dialog) => {
  linkedBy('Aslı Demir', 'q-1')
  const { panel, user } = await openUser('Aslı Demir')
  await panel.findByRole('list', { name: title })

  await user.click(panel.getByRole('button', { name: trigger }))
  expect(await screen.findByRole('dialog', { name: dialog })).toHaveAccessibleDescription(
    /Bu kullanıcının bildiği 1 müşteri bağlantısı çalışmaya devam eder\./,
  )
})

test('B-45: handing a quote over says that its link works on', async () => {
  linkedBy('Aslı Demir', 'q-1')
  signedInAs('Owner')
  const { user } = renderApp('/teklifler?teklif=q-1')

  await user.click(await screen.findByRole('button', { name: 'Sorumluyu değiştir' }))
  expect(
    await screen.findByRole('dialog', { name: 'Sorumluyu değiştir' }),
  ).toHaveAccessibleDescription(
    /Aslı Demir kullanıcısının oluşturduğu müşteri bağlantısı devirden sonra da çalışır\./,
  )
})
