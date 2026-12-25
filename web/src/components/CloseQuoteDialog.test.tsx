import { onlineManager } from '@tanstack/react-query'
import { act, screen, waitFor, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

async function openDialog(id: string, number: string) {
  signedInAs('Owner')
  const app = renderApp(`/teklifler?teklif=${id}`)
  const panel = await screen.findByRole('region', { name: `${number} — revizyon zinciri` })
  const trigger = within(panel).getByRole('button', { name: 'Sonuçlandır' })
  await app.user.click(trigger)
  const dialog = await screen.findByRole('dialog', { name: 'Teklifi sonuçlandır' })
  return { ...app, dialog: within(dialog), trigger }
}

test('AC-4/S-5, AC-10: the dialog takes focus, explains itself, and Esc gives focus back', async () => {
  const { dialog, user, trigger } = await openDialog('q-1', 'TKF-2026-001')

  const won = dialog.getByRole('radio', { name: 'Kazanıldı — kazanılan tutar ₺395.000 (R1)' })
  expect(won).toHaveFocus()
  expect(screen.getByRole('dialog')).toHaveAccessibleDescription(
    'Sonuçlanan teklif kapanır; bir daha revizyon eklenemez ve durumu değişmez.',
  )
  expect(dialog.getByRole('group', { name: 'Sonuç' })).toBeInTheDocument()
  expect(dialog.getByRole('radio', { name: 'Kaybedildi' })).toBeInTheDocument()
  expect(dialog.getByRole('radio', { name: 'Vazgeçildi' })).toBeInTheDocument()

  await user.keyboard('{Escape}')
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(trigger).toHaveFocus()
  expect(backend.calls.some((c) => c.startsWith('close'))).toBe(false)
})

test('AC-4: Vazgeç closes without closing the quote', async () => {
  const { dialog, user, trigger } = await openDialog('q-1', 'TKF-2026-001')

  await user.click(dialog.getByRole('button', { name: 'Vazgeç' }))
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(trigger).toHaveFocus()
  expect(backend.quotes[0]?.status).toBe('InRevision')
})

// A real browser makes the page inert while the dialog is modal and ignores focus() there
// (VERIFY round 1, M-1). jsdom has no modal state, so emulate it: showModal/close toggle `open`,
// and the trigger only takes focus once no dialog is modal any more.
test.each(['{Escape}', 'Vazgeç'])(
  'AC-10: %s leaves the modal state before focus goes back',
  async (how) => {
    const proto = HTMLDialogElement.prototype as Partial<HTMLDialogElement>
    const saved = { showModal: proto.showModal, close: proto.close }
    proto.showModal = function (this: HTMLDialogElement) {
      this.setAttribute('open', '')
    }
    proto.close = function (this: HTMLDialogElement) {
      this.removeAttribute('open')
    }
    try {
      const { dialog, user, trigger } = await openDialog('q-1', 'TKF-2026-001')
      const element = screen.getByRole('dialog') as HTMLDialogElement
      const focus = trigger.focus.bind(trigger)
      const modalAtFocus: boolean[] = []
      trigger.focus = (options?: FocusOptions) => {
        modalAtFocus.push(element.open)
        if (!element.open) focus(options)
      }

      if (how === 'Vazgeç') await user.click(dialog.getByRole('button', { name: 'Vazgeç' }))
      else await user.keyboard(how)

      expect(modalAtFocus).toEqual([false])
      expect(trigger).toHaveFocus()
    } finally {
      proto.showModal = saved.showModal
      proto.close = saved.close
    }
  },
)

test('AC-4: lost needs a reason; with Fiyat the quote closes as KAYBEDİLDİ', async () => {
  const { dialog, user } = await openDialog('q-1', 'TKF-2026-001')

  await user.click(dialog.getByRole('radio', { name: 'Kaybedildi' }))
  const reason = dialog.getByLabelText('Kayıp nedeni (zorunlu)')
  expect(
    within(reason)
      .getAllByRole('option')
      .map((o) => o.textContent),
  ).toEqual(['Seçin', 'Fiyat', 'Rakip', 'Zamanlama', 'Diğer'])
  await user.click(dialog.getByRole('button', { name: 'Sonuçlandır' }))

  expect(dialog.getByText('Kayıp nedeni seçin.')).toBeInTheDocument()
  expect(reason).toHaveAttribute('aria-invalid', 'true')
  expect(reason).toHaveAccessibleDescription('Kayıp nedeni seçin.')
  expect(backend.calls.some((c) => c.startsWith('close'))).toBe(false)

  await user.selectOptions(reason, 'Fiyat')
  await user.click(dialog.getByRole('button', { name: 'Sonuçlandır' }))

  await waitFor(() => {
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
  expect(backend.calls).toContain('close {"version":1,"outcome":"Lost","lossReason":"Price"}')
  const row = screen.getByRole('button', { name: 'Depo Otomasyon' }).closest('tr')
  expect(row).not.toBeNull()
  await waitFor(() => {
    expect(within(row as HTMLElement).getByText('KAYBEDİLDİ')).toBeInTheDocument()
  })
  expect(within(row as HTMLElement).getByText('Neden: Fiyat')).toBeInTheDocument()
})

test('AC-4: won records the current revision amount and the chain says so', async () => {
  const { dialog, user } = await openDialog('q-1', 'TKF-2026-001')

  await user.click(dialog.getByRole('radio', { name: /Kazanıldı/ }))
  await user.click(dialog.getByRole('button', { name: 'Sonuçlandır' }))

  expect(await screen.findByText('Kazanılan tutar: ₺395.000')).toBeInTheDocument()
  expect(backend.calls).toContain('close {"version":1,"outcome":"Won","lossReason":null}')
  const panel = screen.getByRole('region', { name: 'TKF-2026-001 — revizyon zinciri' })
  expect(within(panel).queryByRole('button', { name: 'Sonuçlandır' })).not.toBeInTheDocument()
})

test('AC-4: a draft can only be abandoned', async () => {
  const { dialog } = await openDialog('q-4', 'TKF-2026-004')

  expect(dialog.getAllByRole('radio')).toHaveLength(1)
  expect(dialog.getByRole('radio', { name: 'Vazgeçildi' })).toHaveFocus()
})

test('R-11: a quote changed meanwhile is not closed; the dialog says why', async () => {
  const { dialog, user } = await openDialog('q-1', 'TKF-2026-001')
  const quote = backend.quotes[0]
  if (quote) quote.version = 2

  await user.click(dialog.getByRole('radio', { name: 'Vazgeçildi' }))
  await user.click(dialog.getByRole('button', { name: 'Sonuçlandır' }))

  expect(
    await dialog.findByText('Teklif bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(backend.quotes[0]?.status).toBe('InRevision')
})

// Spec 0005, S-4: winning also opens the job with its revenue plan.
const previewRows = (dialog: { getByRole: typeof screen.getByRole }) =>
  Array.from(
    dialog.getByRole('group', { name: 'Plan önizlemesi' }).querySelectorAll('.kv-row'),
  ).map((row) => row.textContent)

test('spec 0005 AC-2/S-4: the untouched default sends no plan; the new job is announced and linked', async () => {
  const { dialog, user } = await openDialog('q-1', 'TKF-2026-001')

  expect(dialog.queryByLabelText('Gelir planı dağıtımı')).not.toBeInTheDocument()
  await user.click(dialog.getByRole('radio', { name: /Kazanıldı/ }))
  const allocation = dialog.getByLabelText('Gelir planı dağıtımı')
  expect(allocation).toHaveDisplayValue('Tek seferlik (varsayılan)')
  expect(allocation).toHaveAccessibleDescription(
    'Teklif kazanılınca işi de açılır. Seçim yapmazsanız plan tek seferlik ve bu aydır.',
  )
  expect(previewRows(dialog)).toEqual(['Aralık 2026₺395.000,00', 'Toplam₺395.000,00'])
  await user.click(dialog.getByRole('button', { name: 'Sonuçlandır' }))

  const message = await screen.findByText('İŞ-005 işi açıldı.')
  expect(message).toHaveAttribute('role', 'status')
  await waitFor(() => expect(message).toHaveFocus())
  expect(backend.calls).toContain('close {"version":1,"outcome":"Won","lossReason":null}')
  expect(screen.getByRole('link', { name: 'İŞ-005 gelir planını göster' })).toHaveAttribute(
    'href',
    '/isler?is=j-5',
  )
})

test('spec 0005 AC-2, AC-3/S-4: three instalments are previewed to the kuruş and sent as chosen', async () => {
  const quote = backend.quotes[0]
  const last = quote?.revisions.at(-1)
  if (last) last.amount = '100000.00'
  const { dialog, user } = await openDialog('q-1', 'TKF-2026-001')

  await user.click(dialog.getByRole('radio', { name: /Kazanıldı/ }))
  await user.selectOptions(dialog.getByLabelText('Gelir planı dağıtımı'), 'Eşit taksit')
  await user.type(dialog.getByLabelText('Taksit sayısı'), '3')
  await user.selectOptions(dialog.getByLabelText('İlk ay'), 'Ocak 2027')
  expect(previewRows(dialog)).toEqual([
    'Ocak 2027₺33.333,33',
    'Şubat 2027₺33.333,33',
    'Mart 2027₺33.333,34',
    'Toplam₺100.000,00',
  ])
  await user.click(dialog.getByRole('button', { name: 'Sonuçlandır' }))

  await screen.findByText('İŞ-005 işi açıldı.')
  expect(backend.calls).toContain(
    'close {"version":1,"outcome":"Won","lossReason":null,"plan":{"kind":"Installments","firstMonth":"2027-01","installments":3,"lastMonth":null}}',
  )
})

test('spec 0005 AC-3/S-4: an instalment count out of range keeps the quote open', async () => {
  const { dialog, user } = await openDialog('q-1', 'TKF-2026-001')

  await user.click(dialog.getByRole('radio', { name: /Kazanıldı/ }))
  await user.selectOptions(dialog.getByLabelText('Gelir planı dağıtımı'), 'Eşit taksit')
  const count = dialog.getByLabelText('Taksit sayısı')
  for (const wrong of ['1', '61', '2,5']) {
    await user.clear(count)
    await user.type(count, wrong)
    await user.click(dialog.getByRole('button', { name: 'Sonuçlandır' }))
    expect(count).toHaveAttribute('aria-invalid', 'true')
    expect(count).toHaveAccessibleDescription('Taksit sayısı 2 ile 60 arasında olmalı.')
  }
  expect(backend.calls.some((c) => c.startsWith('close'))).toBe(false)

  await user.clear(count)
  await user.type(count, '60')
  expect(previewRows(dialog)).toEqual([
    'Aralık 2026₺6.583,33',
    'Ocak 2027₺6.583,33',
    '… 57 ay daha',
    'Kasım 2031₺6.583,53',
    'Toplam₺395.000,00',
  ])
})

test('spec 0005 R-4/S-4: open-ended says the amount is each month’s; the server’s field error shows on its field', async () => {
  server.use(
    http.post('*/api/quotes/:id/close', () =>
      HttpResponse.json(
        { status: 400, errors: { firstMonth: ['İlk ay en çok 12 ay ileride olabilir.'] } },
        { status: 400 },
      ),
    ),
  )
  const { dialog, user } = await openDialog('q-1', 'TKF-2026-001')

  await user.click(dialog.getByRole('radio', { name: /Kazanıldı/ }))
  await user.selectOptions(dialog.getByLabelText('Gelir planı dağıtımı'), 'Aylık süresiz')
  expect(
    dialog.getByText('Aralık 2026 ayından başlayarak her ay ₺395.000,00; iş bitirilene kadar.'),
  ).toBeInTheDocument()
  await user.click(dialog.getByRole('button', { name: 'Sonuçlandır' }))

  await waitFor(() => {
    expect(dialog.getByLabelText('İlk ay')).toHaveAccessibleDescription(
      'İlk ay en çok 12 ay ileride olabilir.',
    )
  })
  expect(screen.getByRole('dialog')).toBeInTheDocument()
})

test('spec 0005 AC-9: a quote read again while the dialog is open is not won at an amount nobody chose', async () => {
  const { dialog, user } = await openDialog('q-1', 'TKF-2026-001')
  await user.click(dialog.getByRole('radio', { name: /Kazanıldı/ }))
  const quote = backend.quotes[0]
  const last = quote?.revisions.at(-1)
  if (!quote || !last) throw new Error('no quote')
  quote.version = 2
  quote.title = 'Değişen teklif'
  last.amount = '1000.00'

  act(() => onlineManager.setOnline(false))
  act(() => onlineManager.setOnline(true))
  await screen.findByText(/^Değişen teklif · /)
  expect(previewRows(dialog)).toEqual(['Aralık 2026₺395.000,00', 'Toplam₺395.000,00'])
  await user.click(dialog.getByRole('button', { name: 'Sonuçlandır' }))

  expect(
    await dialog.findByText('Teklif bu arada değişti; sayfayı yenileyip tekrar deneyin.'),
  ).toBeInTheDocument()
  expect(backend.calls).toContain('close {"version":1,"outcome":"Won","lossReason":null}')
  expect(quote.status).toBe('InRevision')
})

test('spec 0005 AC-3/S-4: a changed allocation drops the errors of the one before', async () => {
  server.use(
    http.post('*/api/quotes/:id/close', () =>
      HttpResponse.json(
        { status: 400, errors: { firstMonth: ['İlk ay en çok 12 ay ileride olabilir.'] } },
        { status: 400 },
      ),
    ),
  )
  const { dialog, user } = await openDialog('q-1', 'TKF-2026-001')
  await user.click(dialog.getByRole('radio', { name: /Kazanıldı/ }))
  const allocation = dialog.getByLabelText('Gelir planı dağıtımı')
  await user.selectOptions(allocation, 'Aylık süresiz')
  await user.click(dialog.getByRole('button', { name: 'Sonuçlandır' }))
  await waitFor(() => {
    expect(dialog.getByLabelText('İlk ay')).toHaveAttribute('aria-invalid', 'true')
  })

  await user.selectOptions(allocation, 'Eşit taksit')
  expect(dialog.getByLabelText('İlk ay')).not.toHaveAttribute('aria-invalid')
  expect(dialog.queryByText('İlk ay en çok 12 ay ileride olabilir.')).not.toBeInTheDocument()

  await user.click(dialog.getByRole('button', { name: 'Sonuçlandır' }))
  const count = dialog.getByLabelText('Taksit sayısı')
  expect(count).toHaveAttribute('aria-invalid', 'true')
  await user.type(count, '3')
  expect(count).not.toHaveAttribute('aria-invalid')
})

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

test('spec 0005 AC-10/S-4: when the refetches after a reconnect fail, the win dialog keeps its choices', async () => {
  const { dialog, user } = await openDialog('q-1', 'TKF-2026-001')
  await user.click(dialog.getByRole('radio', { name: /Kazanıldı/ }))
  await user.selectOptions(dialog.getByLabelText('Gelir planı dağıtımı'), 'Eşit taksit')
  await user.type(dialog.getByLabelText('Taksit sayısı'), '3')

  await reconnectAndFail()

  expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  expect(screen.getByRole('dialog', { name: 'Teklifi sonuçlandır' })).toBeInTheDocument()
  expect(dialog.getByLabelText('Taksit sayısı')).toHaveValue('3')
  await user.click(dialog.getByRole('button', { name: 'Sonuçlandır' }))
  await waitFor(() => {
    expect(backend.calls).toContain(
      'close {"version":1,"outcome":"Won","lossReason":null,"plan":{"kind":"Installments","firstMonth":"2026-12","installments":3,"lastMonth":null}}',
    )
  })
})
