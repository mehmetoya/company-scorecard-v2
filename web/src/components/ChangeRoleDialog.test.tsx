import { onlineManager } from '@tanstack/react-query'
import { act, screen, waitFor, within } from '@testing-library/react'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'

async function openRoleDialog(person: string) {
  signedInAs('Owner')
  const app = renderApp('/ayarlar')
  await app.user.click(await screen.findByRole('button', { name: person }))
  const trigger = screen.getByRole('button', { name: 'Rolü değiştir' })
  await app.user.click(trigger)
  const dialog = within(await screen.findByRole('dialog', { name: 'Rolü değiştir' }))
  return { ...app, dialog, trigger }
}

test('AC-4/S-7: the new role shows in the list and focus goes back', async () => {
  const { dialog, user, trigger } = await openRoleDialog('Aslı Demir')

  expect(screen.getByRole('dialog')).toHaveAccessibleDescription('Aslı Demir · şu anki rol Satış')
  const select = dialog.getByLabelText('Yeni rol')
  expect(select).toHaveFocus()
  expect(select).toHaveValue('Sales')
  await user.selectOptions(select, 'Finans')
  await user.click(dialog.getByRole('button', { name: 'Kaydet' }))

  await waitFor(() => {
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
  expect(backend.calls).toContain('role u-2 Finance')
  expect(trigger).toHaveFocus()
  expect(screen.getByText('Aslı Demir kullanıcısının yeni rolü: Finans.')).toBeInTheDocument()
  expect(await screen.findByRole('row', { name: /Aslı Demir.*Finans/ })).toBeInTheDocument()
})

test('AC-4/S-7: the last owner keeps the role and the dialog says why', async () => {
  const { dialog, user } = await openRoleDialog('Selim Boreas')

  await user.selectOptions(dialog.getByLabelText('Yeni rol'), 'Satış')
  await user.click(dialog.getByRole('button', { name: 'Kaydet' }))

  expect(await dialog.findByRole('alert')).toHaveTextContent(
    'Kurumda en az bir etkin Sahip kalmalı. Önce başka bir kullanıcıya Sahip rolü verin.',
  )
  expect(dialog.getByLabelText('Yeni rol')).toBeInvalid()
  expect(backend.users.find((u) => u.id === 'u-1')?.role).toBe('Owner')
})

test('AC-4: an owner who gives up the own role is signed out at once', async () => {
  const other = backend.users.find((u) => u.id === 'u-3')
  if (!other) throw new Error('u-3 missing')
  other.role = 'Owner'
  const { dialog, user, router } = await openRoleDialog('Selim Boreas')

  await user.selectOptions(dialog.getByLabelText('Yeni rol'), 'Satış')
  await user.click(dialog.getByRole('button', { name: 'Kaydet' }))

  await waitFor(() => {
    expect(router.state.location.pathname).toBe('/giris')
  })
  expect(backend.users.find((u) => u.id === 'u-1')?.role).toBe('Sales')
})

test('AC-4: an untouched role never overwrites what another owner saved meanwhile', async () => {
  const { dialog, user } = await openRoleDialog('Aslı Demir')

  const sales = backend.users.find((u) => u.id === 'u-2')
  if (!sales) throw new Error('u-2 missing')
  sales.role = 'Finance'
  // TanStack Query reads the list again on reconnect.
  act(() => {
    onlineManager.setOnline(false)
    onlineManager.setOnline(true)
  })
  expect(
    await screen.findByRole('row', { name: /Aslı Demir.*Finans/, hidden: true }),
  ).toBeInTheDocument()
  expect(dialog.getByLabelText('Yeni rol')).toHaveValue('Sales')

  await user.click(dialog.getByRole('button', { name: 'Kaydet' }))
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(backend.calls.some((c) => c.startsWith('role'))).toBe(false)
  expect(sales.role).toBe('Finance')
})

test.each(['{Escape}', 'Vazgeç'])('S-7: %s changes nothing', async (how) => {
  const { dialog, user, trigger } = await openRoleDialog('Aslı Demir')

  if (how === 'Vazgeç') await user.click(dialog.getByRole('button', { name: how }))
  else await user.keyboard(how)
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(trigger).toHaveFocus()
  expect(backend.calls.some((c) => c.startsWith('role'))).toBe(false)
})
