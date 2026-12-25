import { screen, waitFor, within } from '@testing-library/react'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'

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
