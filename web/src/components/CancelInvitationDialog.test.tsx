import { screen, waitFor, within } from '@testing-library/react'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'

// B-33: an invitation nobody used can be taken back, so its e-mail is free again.
async function openDialog() {
  signedInAs('Owner')
  const app = renderApp('/ayarlar')
  await app.user.click(await screen.findByRole('button', { name: 'Mert Ilgaz' }))
  const trigger = screen.getByRole('button', { name: 'Daveti iptal et' })
  await app.user.click(trigger)
  const dialog = within(
    await screen.findByRole('dialog', { name: 'Mert Ilgaz için davet iptal edilsin mi?' }),
  )
  return { ...app, dialog, trigger }
}

test('B-33: cancelling asks first, then the user is gone from the list', async () => {
  const { dialog, user } = await openDialog()

  expect(screen.getByRole('dialog')).toHaveAccessibleDescription(
    'Davet bağlantısı artık açılmaz ve kişi listeden silinir. mert@boreas.test yeniden davet edilebilir.',
  )
  expect(dialog.getByRole('button', { name: 'Vazgeç' })).toHaveFocus()
  expect(backend.calls.some((c) => c.startsWith('cancel-invitation'))).toBe(false)
  await user.click(dialog.getByRole('button', { name: 'Daveti iptal et' }))

  await waitFor(() => {
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
  expect(backend.calls).toContain('cancel-invitation u-5')
  expect(screen.queryByRole('button', { name: 'Mert Ilgaz' })).not.toBeInTheDocument()
  expect(screen.getByText('Mert Ilgaz için davet iptal edildi.')).toHaveAttribute('role', 'status')
  // The panel with its button is gone: the page's own button keeps the place.
  expect(screen.getByRole('button', { name: 'Davet et' })).toHaveFocus()
})

test('B-33: a refusal is shown and the dialog stays', async () => {
  const { dialog, user } = await openDialog()
  const mert = backend.users.find((u) => u.id === 'u-5')
  if (mert) mert.status = 'Active'

  await user.click(dialog.getByRole('button', { name: 'Daveti iptal et' }))
  expect(await dialog.findByRole('alert')).toHaveTextContent('şu anki durumunda yapılamaz')
})

test('B-33: Vazgeç keeps the invitation; only a waiting one has the button', async () => {
  const { dialog, trigger, user } = await openDialog()

  await user.click(dialog.getByRole('button', { name: 'Vazgeç' }))
  expect(trigger).toHaveFocus()
  expect(backend.calls.some((c) => c.startsWith('cancel-invitation'))).toBe(false)

  await user.click(screen.getByRole('button', { name: 'Aslı Demir' }))
  expect(screen.queryByRole('button', { name: 'Daveti iptal et' })).not.toBeInTheDocument()
})
