import { screen, within } from '@testing-library/react'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'

async function openLinkDialog(person: string, button: string, title: string) {
  signedInAs('Owner')
  const app = renderApp('/ayarlar')
  await app.user.click(await screen.findByRole('button', { name: person }))
  const trigger = screen.getByRole('button', { name: button })
  await app.user.click(trigger)
  const dialog = within(await screen.findByRole('dialog', { name: title }))
  return { ...app, dialog, trigger }
}

const keyOf = (id: string) => Object.entries(backend.links).find(([, user]) => user === id)?.[0]

test('AC-2/S-3: inviting again shows the new link, its key only in the fragment', async () => {
  const { dialog, user } = await openLinkDialog(
    'Mert Ilgaz',
    'Yeniden davet et',
    'Davet bağlantısı hazır',
  )

  expect(backend.calls).toContain('invitation u-5')
  const key = keyOf('u-5')
  expect(key).toBeTruthy()
  const address = dialog.getByLabelText('Davet bağlantısı')
  expect(address).toHaveValue(`${window.location.origin}/davet#${key ?? ''}`)
  expect(address).toHaveAttribute('readonly')
  expect(screen.getByRole('dialog')).toHaveAccessibleDescription(
    'Bu bağlantı yalnız şimdi gösterilir. Kopyalayıp kişiye kendiniz iletin.',
  )
  expect(dialog.getByText('Mert Ilgaz · mert@boreas.test · Görüntüleyici')).toBeInTheDocument()
  expect(
    dialog.getByText(
      /^\d\d\.\d\d\.\d{4} tarihine kadar geçerli, tek kullanımlık\. Yeniden davet ederseniz/,
    ),
  ).toBeInTheDocument()

  await user.click(dialog.getByRole('button', { name: 'Kopyala' }))
  expect(await dialog.findByText('Bağlantı kopyalandı.')).toBeInTheDocument()
  expect(await navigator.clipboard.readText()).toBe(`${window.location.origin}/davet#${key ?? ''}`)
})

test('AC-2/S-3: closing forgets the link and gives focus back', async () => {
  const { dialog, user, trigger } = await openLinkDialog(
    'Mert Ilgaz',
    'Yeniden davet et',
    'Davet bağlantısı hazır',
  )

  const key = keyOf('u-5') ?? 'missing'
  expect(dialog.getByRole('button', { name: 'Kopyala' })).toHaveFocus()
  await user.keyboard('{Escape}')
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(trigger).toHaveFocus()
  expect(document.body.innerHTML).not.toContain(key)
})

test('AC-6/S-3: a password link opens the reset page and names day and time', async () => {
  const { dialog } = await openLinkDialog(
    'Aslı Demir',
    'Parola sıfırlama bağlantısı',
    'Parola sıfırlama bağlantısı hazır',
  )

  expect(backend.calls).toContain('password-link u-2')
  expect(dialog.getByLabelText('Parola sıfırlama bağlantısı')).toHaveValue(
    `${window.location.origin}/parola-sifirla#${keyOf('u-2') ?? ''}`,
  )
  expect(
    dialog.getByText(/^\d\d\.\d\d\.\d{4} \d\d:\d\d tarihine kadar geçerli, tek kullanımlık\./),
  ).toBeInTheDocument()
})

test('S-3: when the browser refuses the clipboard, the link is selected for the user', async () => {
  const { dialog, user } = await openLinkDialog(
    'Mert Ilgaz',
    'Yeniden davet et',
    'Davet bağlantısı hazır',
  )
  vi.spyOn(navigator.clipboard, 'writeText').mockRejectedValueOnce(new Error('denied'))

  await user.click(dialog.getByRole('button', { name: 'Kopyala' }))
  expect(
    await dialog.findByText('Kopyalanamadı; seçili bağlantıyı kendiniz kopyalayın.'),
  ).toBeInTheDocument()
  const address = dialog.getByLabelText<HTMLInputElement>('Davet bağlantısı')
  expect([address.selectionStart, address.selectionEnd]).toEqual([0, address.value.length])
})
