import { QueryClient, QueryClientProvider, onlineManager } from '@tanstack/react-query'
import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { PUBLIC_KEY, TRACE_ID, backend, samplePublicQuote } from '../test/handlers'
import { server } from '../test/server'
import { PublicQuoteApp } from './PublicQuoteApp'
import { PublicQuotePage } from './PublicQuotePage'
import type { PublicQuote } from './publicApi'

function openLink(changes: Partial<PublicQuote> = {}, key = PUBLIC_KEY) {
  backend.publicQuote = { ...samplePublicQuote(), ...changes }
  window.history.replaceState(null, '', key ? `/onay#${key}` : '/onay')
  return { ...render(<PublicQuoteApp />), user: userEvent.setup() }
}

const approveButton = () => screen.findByRole('button', { name: 'Teklifi onayla' })

afterEach(() => {
  vi.useRealTimers()
  window.history.replaceState(null, '', '/')
})

test('AC-3/S-3: the customer sees the last sent revision and nothing internal', async () => {
  openLink()

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Paketleme Hattı Otomasyonu' }),
  ).toBeInTheDocument()
  expect(screen.getByRole('banner')).toHaveTextContent('Boreas Mühendislik A.Ş.')
  expect(screen.getByText('Teklif TKF-2026-044 · Revizyon R0')).toBeInTheDocument()
  expect(screen.getByText('₺480.000')).toBeInTheDocument()
  expect(screen.getByText('KDV hariç')).toBeInTheDocument()
  expect(screen.getByText(/Konveyör, PLC ve devreye alma\./)).toBeInTheDocument()
  expect(screen.getByText('20.01.2027')).toBeInTheDocument()
  expect(await approveButton()).toHaveAttribute('aria-disabled', 'false')
  expect(document.title).toBe('Teklif TKF-2026-044')
})

test('AC-4/S-4/S-5: the customer confirms with a name and gets the record', async () => {
  const { user } = openLink()
  await user.click(await approveButton())

  expect(screen.getByRole('heading', { level: 1, name: 'Teklifi onaylayın' })).toHaveFocus()
  expect(
    screen.getByText(
      'Bu onay sipariş teyididir, e-imza değildir. Adınız, onay zamanı ve IP adresiniz kaydedilir.',
    ),
  ).toBeInTheDocument()
  // Keyboard only: Enter in the field submits.
  await user.type(screen.getByRole('textbox', { name: 'Ad soyad' }), '  Deniz Örnek {Enter}')

  const done = await screen.findByRole('heading', { level: 1, name: 'Teklif onaylandı' })
  await waitFor(() => expect(done).toHaveFocus())
  expect(screen.getByText('ONAYLANDI')).toBeInTheDocument()
  expect(
    screen.getByText(
      'Deniz Örnek tarafından 25.12.2026 16.05 tarihinde onaylandı. Bu bir sipariş teyididir, e-imza değildir.',
    ),
  ).toBeInTheDocument()
  expect(
    screen.getByText('Bağlantı 15.01.2027 16.05 tarihine kadar bu kaydı gösterir.'),
  ).toBeInTheDocument()
  expect(backend.calls).toEqual([
    'public-quote',
    'public-approve {"revision":0,"name":"Deniz Örnek"}',
  ])
})

test('AC-4/S-4: a missing name is refused next to its field; going back keeps the typed name', async () => {
  const { user } = openLink()
  await user.click(await approveButton())
  await user.click(screen.getByRole('button', { name: 'Onaylıyorum' }))

  const name = screen.getByRole('textbox', { name: 'Ad soyad' })
  expect(name).toHaveAccessibleDescription(/^Ad soyad girin\./)
  expect(name).toHaveAttribute('aria-invalid', 'true')
  expect(name).toHaveFocus()
  expect(backend.calls).toEqual(['public-quote'])

  await user.type(name, 'Deniz')
  await user.click(screen.getByRole('button', { name: 'Geri dön' }))
  await user.click(await approveButton())
  expect(screen.getByRole('textbox', { name: 'Ad soyad' })).toHaveValue('Deniz')
})

test('AC-5: when a new revision was sent meanwhile, the page shows it and asks again', async () => {
  const { user } = openLink()
  await user.click(await approveButton())
  backend.publicQuote = { ...samplePublicQuote(), revision: 1, amount: '455000.00' }
  await user.type(screen.getByRole('textbox', { name: 'Ad soyad' }), 'Deniz Örnek{Enter}')

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Teklif bu arada güncellendi ve onayınız alınmadı. Güncel hâlini inceleyip yeniden onaylayın.',
  )
  expect(screen.getByText('Teklif TKF-2026-044 · Revizyon R1')).toBeInTheDocument()
  expect(screen.getByText('₺455.000')).toBeInTheDocument()
})

/** The connection drops and returns; queries that listen for it read again. */
function reconnect() {
  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
}

test('AC-5: a reconnect reads nothing by itself, so the screen stays what the customer read', async () => {
  openLink()
  await approveButton()
  backend.publicQuote = { ...samplePublicQuote(), revision: 1, amount: '455000.00' }
  reconnect()
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)))
  expect(backend.calls).toEqual(['public-quote'])
  expect(screen.getByText('₺480.000')).toBeInTheDocument()
})

test('AC-5: even if the quote is read again meanwhile, the approval carries the revision shown', async () => {
  backend.publicQuote = samplePublicQuote()
  const user = userEvent.setup()
  // The library's own defaults: this client does read again after a reconnect.
  render(
    <QueryClientProvider client={new QueryClient()}>
      <PublicQuotePage linkKey={PUBLIC_KEY} visit={1} />
    </QueryClientProvider>,
  )
  await user.click(await approveButton())
  backend.publicQuote = { ...samplePublicQuote(), revision: 1, amount: '455000.00' }
  reconnect()
  await waitFor(() => expect(backend.calls).toEqual(['public-quote', 'public-quote']))
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)))

  expect(screen.getByText('₺480.000')).toBeInTheDocument()
  await user.type(screen.getByRole('textbox', { name: 'Ad soyad' }), 'Deniz Örnek{Enter}')

  // The server refuses the old revision, and the page shows the one in force.
  expect(await screen.findByText('₺455.000')).toBeInTheDocument()
  expect(backend.calls).toContain('public-approve {"revision":0,"name":"Deniz Örnek"}')
  expect(backend.publicQuote.approval).toBeNull()
  expect(screen.getByRole('alert')).toBeInTheDocument()
})

test.each([
  [
    'Updating',
    'Teklif güncelleniyor',
    'Firma yeni bir revizyon hazırlıyor. Yeni revizyon gönderilince onaylayabilirsiniz.',
  ],
  [
    'Expired',
    'Teklifin süresi geçti',
    'Geçerlilik 20.01.2027 tarihinde doldu. Güncel teklif için firmayla görüşün.',
  ],
  ['Closed', 'Teklif kapandı', 'Firma bu teklifi kapattı; artık onaylanamaz.'],
] as const)('AC-5/S-7: %s says why the quote cannot be approved', async (state, title, body) => {
  const { user } = openLink({ state })

  const button = await approveButton()
  expect(button).toHaveAttribute('aria-disabled', 'true')
  expect(button).toHaveAccessibleDescription(`${title} ${body}`)
  await user.click(button)
  expect(screen.queryByRole('textbox')).not.toBeInTheDocument()
})

test.each([
  ['Updating', 'Teklif güncelleniyor'],
  ['Expired', 'Teklifin süresi geçti'],
  ['Closed', 'Teklif kapandı'],
] as const)(
  'AC-5/S-7: an approval refused because of %s says that it was not taken, and why',
  async (state, title) => {
    const { user } = openLink()
    await user.click(await approveButton())
    backend.publicQuote = { ...samplePublicQuote(), state }
    await user.type(screen.getByRole('textbox', { name: 'Ad soyad' }), 'Deniz Örnek{Enter}')

    const reason = await screen.findByRole('alert')
    expect(reason).toHaveTextContent(`Onayınız alınmadı. ${title}`)
    await waitFor(() => expect(reason).toHaveFocus())
    expect(await approveButton()).toHaveAttribute('aria-disabled', 'true')
  },
)

test('AC-5/S-7: a customer who only opens a closed quote is not told about an approval', async () => {
  openLink({ state: 'Closed' })
  await approveButton()
  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  expect(screen.queryByText(/Onayınız alınmadı/)).not.toBeInTheDocument()
})

test('AC-4/S-5: the link shows the record on a later visit', async () => {
  openLink({
    state: 'Approved',
    approval: { name: 'Deniz Örnek', approvedAt: '2026-12-25T13:05:00Z' },
  })
  expect(await screen.findByRole('heading', { name: 'Teklif onaylandı' })).toBeInTheDocument()
  expect(screen.queryByRole('button')).not.toBeInTheDocument()
})

test('AC-2/S-6: an unknown key and a missing key get the same answer', async () => {
  const unknown = openLink({}, 'x'.repeat(43))
  expect(
    await screen.findByRole('heading', { name: 'Bağlantı geçersiz ya da süresi dolmuş' }),
  ).toBeInTheDocument()
  expect(
    screen.getByText('Teklifi size gönderen kişiden yeni bir bağlantı isteyin.'),
  ).toBeInTheDocument()
  const text = document.body.textContent
  unknown.unmount()

  openLink({}, '')
  expect(document.body.textContent).toBe(text)
})

test('S-6: opening another link in the same tab leaves the first quote', async () => {
  openLink()
  await approveButton()
  act(() => {
    window.location.hash = '#baska-anahtar'
  })
  expect(
    await screen.findByRole('heading', { name: 'Bağlantı geçersiz ya da süresi dolmuş' }),
  ).toBeInTheDocument()
  expect(screen.queryByText('₺480.000')).not.toBeInTheDocument()
})

test('AC-7/S-8: too many requests counts down on the button, then lets the customer retry', async () => {
  vi.useFakeTimers({ toFake: ['Date', 'setInterval', 'clearInterval'] })
  backend.publicRetryAfter = 42
  const { user } = openLink()

  const button = await screen.findByRole('button', { name: /Tekrar dene/ })
  expect(
    screen.getByText('Kısa sürede çok fazla deneme yapıldı. 42 saniye sonra tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(button).toHaveTextContent('Tekrar dene — 42 sn')
  await user.click(button)
  expect(backend.calls).toHaveLength(1)

  act(() => {
    vi.advanceTimersByTime(42_000)
  })
  expect(button).toHaveAttribute('aria-disabled', 'false')
  backend.publicRetryAfter = null
  await user.click(button)
  expect(await approveButton()).toBeInTheDocument()
})

test('AC-7/S-8: a daily limit says the wait in hours, on the button too', async () => {
  backend.publicRetryAfter = 68_400
  openLink()

  expect(
    await screen.findByText('Kısa sürede çok fazla deneme yapıldı. 19 saat sonra tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(screen.getByRole('button')).toHaveTextContent('Tekrar dene — 19 sa')
})

test('AC-7/S-8: a limit hit while approving keeps the typed name', async () => {
  vi.useFakeTimers({ toFake: ['Date', 'setInterval', 'clearInterval'] })
  const { user } = openLink()
  await user.click(await approveButton())
  backend.publicRetryAfter = 600
  await user.type(screen.getByRole('textbox', { name: 'Ad soyad' }), 'Deniz Örnek{Enter}')

  expect(await screen.findByText(/10 dakika sonra tekrar deneyin/)).toBeInTheDocument()
  act(() => {
    vi.advanceTimersByTime(600_000)
  })
  await user.click(screen.getByRole('button', { name: 'Tekrar dene' }))
  expect(screen.getByRole('textbox', { name: 'Ad soyad' })).toHaveValue('Deniz Örnek')
})

test('a failed load offers a retry; a failed approval says so and changes nothing', async () => {
  const fail = () => HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 })
  server.use(http.get('*/public/quote', fail, { once: true }))
  const { user } = openLink()
  await user.click(await screen.findByRole('button', { name: 'Tekrar dene' }))
  await user.click(await approveButton())

  server.use(http.post('*/public/quote/approval', fail))
  await user.type(screen.getByRole('textbox', { name: 'Ad soyad' }), 'Deniz Örnek{Enter}')
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Onay şu an alınamadı. Biraz sonra tekrar deneyin.',
  )
})

test('AC-10/S-4: while the approval is sent nothing is sent twice, and after a failure the focus stays', async () => {
  const { user } = openLink()
  await user.click(await approveButton())
  let calls = 0
  let answer: (() => void) | undefined
  server.use(
    http.post('*/public/quote/approval', async () => {
      calls += 1
      await new Promise<void>((resolve) => (answer = resolve))
      return HttpResponse.json({ status: 500, traceId: TRACE_ID }, { status: 500 })
    }),
  )
  await user.type(screen.getByRole('textbox', { name: 'Ad soyad' }), 'Deniz Örnek')
  const confirm = screen.getByRole('button', { name: 'Onaylıyorum' })
  await user.click(confirm)
  await waitFor(() => expect(calls).toBe(1))

  // A disabled button would drop the focus to the page.
  expect(confirm).toBeEnabled()
  expect(confirm).toHaveAttribute('aria-disabled', 'true')
  await user.click(confirm)
  await user.click(screen.getByRole('button', { name: 'Geri dön' }))
  await user.type(screen.getByRole('textbox', { name: 'Ad soyad' }), 'x{Enter}')
  expect(screen.getByRole('textbox', { name: 'Ad soyad' })).toHaveValue('Deniz Örnek')
  confirm.focus()
  act(() => answer?.())

  expect(await screen.findByRole('alert')).toHaveTextContent('Onay şu an alınamadı.')
  expect(calls).toBe(1)
  expect(confirm).toHaveFocus()
  expect(confirm).not.toHaveAttribute('aria-disabled', 'true')
})

test('AC-8: the key goes to the API in the header only', async () => {
  const seen: { url: string; authorization: string | null; body: string }[] = []
  server.events.on('request:start', ({ request }) => {
    void request
      .clone()
      .text()
      .then((body) =>
        seen.push({ url: request.url, authorization: request.headers.get('Authorization'), body }),
      )
  })
  const { user } = openLink()
  await user.click(await approveButton())
  await user.type(screen.getByRole('textbox', { name: 'Ad soyad' }), 'Deniz Örnek{Enter}')
  await screen.findByRole('heading', { name: 'Teklif onaylandı' })

  await waitFor(() => expect(seen).toHaveLength(2))
  server.events.removeAllListeners()
  for (const request of seen) {
    expect(request.authorization).toBe(`QuoteKey ${PUBLIC_KEY}`)
    expect(request.url).not.toContain(PUBLIC_KEY)
    expect(request.body).not.toContain(PUBLIC_KEY)
  }
  expect(document.body.innerHTML).not.toContain(PUBLIC_KEY)
})
