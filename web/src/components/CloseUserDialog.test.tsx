import { screen, waitFor, within } from '@testing-library/react'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'

async function openCloseDialog(person: string) {
  signedInAs('Owner')
  const app = renderApp('/ayarlar')
  await app.user.click(await screen.findByRole('button', { name: person }))
  const trigger = screen.getByRole('button', { name: `${person} kullanıcısını kapat` })
  await app.user.click(trigger)
  const dialog = within(await screen.findByRole('dialog', { name: `${person} kapatılsın mı?` }))
  return { ...app, dialog, trigger }
}

test('AC-5/S-6: closing asks first, then the user reads Kapalı', async () => {
  const { dialog, user } = await openCloseDialog('Aslı Demir')

  expect(screen.getByRole('dialog')).toHaveAccessibleDescription(
    'Kullanıcı giriş yapamaz ve bütün oturumları biter; açık sayfalarda erişim en geç 15 dakikada düşer.',
  )
  expect(dialog.getByRole('button', { name: 'Vazgeç' })).toHaveFocus()
  expect(backend.calls).not.toContain('close u-2')
  await user.click(dialog.getByRole('button', { name: 'Kullanıcıyı kapat' }))

  await waitFor(() => {
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
  expect(backend.calls).toContain('close u-2')
  expect(screen.getByRole('heading', { level: 2, name: 'Aslı Demir' })).toHaveFocus()
  expect(await screen.findByRole('row', { name: /Aslı Demir.*Kapalı/ })).toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Yeniden aç' })).toBeInTheDocument()
})

test('AC-4/S-6: the last owner cannot be closed and the dialog says why', async () => {
  const { dialog, user } = await openCloseDialog('Selim Boreas')

  await user.click(dialog.getByRole('button', { name: 'Kullanıcıyı kapat' }))
  expect(await dialog.findByRole('alert')).toHaveTextContent(
    'Kurumda en az bir etkin Sahip kalmalı.',
  )
  expect(backend.users.find((u) => u.id === 'u-1')?.status).toBe('Active')
})

test.each(['{Escape}', 'Vazgeç'])('S-6: %s closes nobody', async (how) => {
  const { dialog, user, trigger } = await openCloseDialog('Aslı Demir')

  if (how === 'Vazgeç') await user.click(dialog.getByRole('button', { name: how }))
  else await user.keyboard(how)
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(trigger).toHaveFocus()
  expect(backend.calls.some((c) => c.startsWith('close'))).toBe(false)
})
