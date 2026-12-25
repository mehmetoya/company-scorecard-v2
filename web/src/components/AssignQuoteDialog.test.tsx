import { onlineManager } from '@tanstack/react-query'
import { act, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

async function openDialog() {
  signedInAs('Owner')
  const app = renderApp('/teklifler?teklif=q-1')
  const panel = await screen.findByRole('region', { name: 'TKF-2026-001 — revizyon zinciri' })
  const trigger = within(panel).getByRole('button', { name: 'Sorumluyu değiştir' })
  await app.user.click(trigger)
  const dialog = within(await screen.findByRole('dialog', { name: 'Sorumluyu değiştir' }))
  return { ...app, dialog, trigger, select: dialog.getByLabelText('Yeni sorumlu') }
}

test('AC-4/S-3: the dialog names the quote and offers everyone but the current responsible', async () => {
  const { dialog, select } = await openDialog()

  expect(select).toHaveFocus()
  expect(screen.getByRole('dialog')).toHaveAccessibleDescription(
    'TKF-2026-001 · Depo Otomasyon · şu anki sorumlu Aslı Demir',
  )
  await dialog.findByRole('option', { name: 'Selim Boreas (Sahip)' })
  expect(
    within(select)
      .getAllByRole('option')
      .map((o) => o.textContent),
  ).toEqual(['Seçin', 'Can Toprak (Satış)', 'Selim Boreas (Sahip)'])
  expect(select).toHaveAccessibleDescription(
    'Yalnız kurumunuzun Sahip ve Satış kullanıcıları listelenir. Eski sorumlu Satış ise bu teklifi artık görmez.',
  )
})

test('AC-4/S-3: Kaydet hands the quote over; the list and the detail show the new responsible', async () => {
  const { dialog, select, trigger, user } = await openDialog()

  await user.selectOptions(
    select,
    await dialog.findByRole('option', { name: 'Can Toprak (Satış)' }),
  )
  await user.click(dialog.getByRole('button', { name: 'Kaydet' }))

  await waitFor(() => {
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
  expect(backend.calls).toContain('assign {"version":1,"userId":"u-5"}')
  expect(
    await screen.findByText(
      'Depo Otomasyon · Vega Lojistik · sorumlu Can Toprak · geçerlilik 15.01.2027',
    ),
  ).toBeInTheDocument()
  const row = screen.getByRole('button', { name: 'Depo Otomasyon' }).closest('tr')
  await waitFor(() => {
    expect(within(row as HTMLElement).getByText('Can Toprak')).toBeInTheDocument()
  })
  expect(trigger).toHaveFocus()
})

test('AC-4: saving without a choice marks the field and sends nothing', async () => {
  const { dialog, select, user } = await openDialog()

  await user.click(dialog.getByRole('button', { name: 'Kaydet' }))

  expect(select).toHaveAttribute('aria-invalid', 'true')
  expect(select).toHaveAccessibleDescription(/^Yeni sorumluyu seçin\./)
  expect(backend.calls.some((c) => c.startsWith('assign '))).toBe(false)
})

test('AC-5/S-4: a quote changed meanwhile is not handed over; the dialog says why', async () => {
  const { dialog, select, user } = await openDialog()
  const quote = backend.quotes[0]
  if (quote) quote.version = 2

  await user.selectOptions(
    select,
    await dialog.findByRole('option', { name: 'Can Toprak (Satış)' }),
  )
  await user.click(dialog.getByRole('button', { name: 'Kaydet' }))

  expect(await dialog.findByRole('alert')).toHaveTextContent(
    'Teklif bu arada değişti; sayfayı yenileyip tekrar deneyin.',
  )
  expect(backend.quotes[0]?.responsibleName).toBe('Aslı Demir')
})

test('AC-4: a person the server refuses is a field error on the choice', async () => {
  server.use(
    http.get('*/api/quotes/assignees', () =>
      HttpResponse.json([{ id: 'u-gone', name: 'Eski Kullanıcı', role: 'Sales' }]),
    ),
  )
  const { dialog, select, user } = await openDialog()

  await user.selectOptions(
    select,
    await dialog.findByRole('option', { name: 'Eski Kullanıcı (Satış)' }),
  )
  await user.click(dialog.getByRole('button', { name: 'Kaydet' }))

  expect(
    await dialog.findByText(
      'Teklif yalnız kurumunuzdaki bir Sahip ya da Satış kullanıcısına devredilebilir.',
    ),
  ).toBeInTheDocument()
  expect(select).toHaveAttribute('aria-invalid', 'true')
})

test('S-3: when the list cannot be loaded the dialog says so and Tekrar dene recovers', async () => {
  let fail = true
  server.use(
    http.get('*/api/quotes/assignees', () =>
      fail ? HttpResponse.json({ status: 500 }, { status: 500 }) : undefined,
    ),
  )
  const { dialog, user } = await openDialog()
  expect(await dialog.findByRole('alert')).toHaveTextContent('Kullanıcı listesi yüklenemedi.')

  fail = false
  await user.click(dialog.getByRole('button', { name: 'Tekrar dene' }))

  expect(await dialog.findByRole('option', { name: 'Can Toprak (Satış)' })).toBeInTheDocument()
  expect(dialog.queryByRole('alert')).not.toBeInTheDocument()
})

// As in CloseQuoteDialog.test.tsx: a real browser ignores focus() while the dialog is still modal,
// so the trigger here only takes focus once the dialog has closed.
test.each(['{Escape}', 'Vazgeç', 'Kaydet'])(
  'AC-5: %s leaves the modal state before focus goes back to the button',
  async (how) => {
    const { dialog, select, trigger, user } = await openDialog()
    const element = screen.getByRole('dialog') as HTMLDialogElement
    const focus = trigger.focus.bind(trigger)
    const modalAtFocus: boolean[] = []
    trigger.focus = (options?: FocusOptions) => {
      modalAtFocus.push(element.open)
      if (!element.open) focus(options)
    }

    if (how === '{Escape}') await user.keyboard(how)
    else {
      if (how === 'Kaydet')
        await user.selectOptions(
          select,
          await dialog.findByRole('option', { name: 'Can Toprak (Satış)' }),
        )
      await user.click(dialog.getByRole('button', { name: how }))
    }

    await waitFor(() => {
      expect(modalAtFocus).toEqual([false])
    })
    expect(trigger).toHaveFocus()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(backend.calls.some((c) => c.startsWith('assign '))).toBe(how === 'Kaydet')
  },
)

/** Every quote read from now on fails; resolves once the ones a reconnect starts have failed. */
async function reconnectAndFail() {
  const refused: string[] = []
  const refuse = ({ request }: { request: Request }) => {
    refused.push(new URL(request.url).pathname)
    return HttpResponse.json({ status: 503 }, { status: 503 })
  }
  server.use(http.get('*/api/quotes', refuse), http.get('*/api/quotes/:id', refuse))
  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await waitFor(() => {
    expect(refused).toEqual(expect.arrayContaining(['/api/quotes', '/api/quotes/q-1']))
  })
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)))
}

test('spec 0005 AC-10: when the refetches after a reconnect fail, the open dialog keeps the chosen person', async () => {
  const { dialog, select, user } = await openDialog()
  await user.selectOptions(
    select,
    await dialog.findByRole('option', { name: 'Can Toprak (Satış)' }),
  )

  await reconnectAndFail()

  // The people could not be read again either; the dialog says so itself and keeps its list.
  expect(dialog.getByRole('alert')).toBeInTheDocument()
  expect(screen.getAllByRole('alert')).toHaveLength(1)
  expect(screen.getByRole('dialog', { name: 'Sorumluyu değiştir' })).toBeInTheDocument()
  expect(select).toHaveDisplayValue('Can Toprak (Satış)')
})

test('spec 0005 AC-9: a quote read again while the dialog is open is not handed over unseen', async () => {
  const { dialog, select, user } = await openDialog()
  await user.selectOptions(
    select,
    await dialog.findByRole('option', { name: 'Can Toprak (Satış)' }),
  )
  const quote = backend.quotes[0]
  if (!quote) throw new Error('no quote')
  quote.version = 2
  quote.title = 'Değişen teklif'

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await screen.findByText(/^Değişen teklif · /)
  await user.click(dialog.getByRole('button', { name: 'Kaydet' }))

  expect(
    await dialog.findByText('Teklif bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(backend.calls).toContain('assign {"version":1,"userId":"u-5"}')
  expect(quote.responsibleName).toBe('Aslı Demir')
})

test('B-24: with nobody to hand the quote to, the dialog says so and does not offer Kaydet', async () => {
  server.use(
    http.get('*/api/quotes/assignees', () =>
      HttpResponse.json([{ id: 'u-2', name: 'Aslı Demir', role: 'Sales' }]),
    ),
  )
  const { dialog, select } = await openDialog()

  expect(await dialog.findByText('Devredilebilecek başka kullanıcı yok.')).toBeInTheDocument()
  expect(dialog.getByRole('button', { name: 'Kaydet' })).toBeDisabled()
  expect(select).toHaveAccessibleDescription(/^Devredilebilecek başka kullanıcı yok\./)
  expect(dialog.queryByText('Yeni sorumluyu seçin.')).not.toBeInTheDocument()
})
