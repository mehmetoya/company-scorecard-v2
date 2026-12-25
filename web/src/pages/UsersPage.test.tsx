import { onlineManager } from '@tanstack/react-query'
import { act, screen, waitFor, within } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

async function openUsers() {
  signedInAs('Owner')
  const app = renderApp('/ayarlar')
  const table = await screen.findByRole('table', { name: 'Kullanıcılar' })
  return { ...app, table }
}

test('AC-1/S-1: the owner sees every user with e-mail, role and status', async () => {
  const { table } = await openUsers()

  expect(
    screen.getByRole('heading', { level: 1, name: 'Kullanıcılar — 3 etkin, 1 davet, 1 kapalı' }),
  ).toBeInTheDocument()
  const rows = within(table).getAllByRole('row').slice(1)
  expect(rows.map((row) => row.textContent)).toEqual([
    'Aslı Demirasli@boreas.testSatışEtkin',
    'Can Toprakcan.toprak@boreas.testSatışKapalı',
    'Mert Ilgazmert@boreas.testGörüntüleyiciDavet bekliyorBağlantı 25.12.2026 tarihine kadar',
    'Murat Kayamurat@boreas.testFinansEtkin',
    'Selim Boreasselim@boreas.testSahipEtkin',
  ])
  expect(
    screen.getByText('Rolünü ya da durumunu değiştirmek için listeden bir kullanıcı seçin.'),
  ).toBeInTheDocument()
})

test.each(['Sales', 'Finance', 'Viewer'] as const)(
  'AC-1: the %s role gets the no-access page and asks the server for no user',
  async (role) => {
    const asked = vi.fn()
    server.use(
      http.get('*/api/users', () => {
        asked()
        return HttpResponse.json([])
      }),
    )
    signedInAs(role)
    renderApp('/ayarlar')

    expect(await screen.findByText(/erişiminiz yok/)).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
    expect(asked).not.toHaveBeenCalled()
  },
)

test('S-1: status and search narrow the list, Turkish letters included', async () => {
  const { user } = await openUsers()

  await user.selectOptions(screen.getByLabelText('Durum'), 'Davet bekliyor')
  expect(screen.getByRole('button', { name: 'Mert Ilgaz' })).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Aslı Demir' })).not.toBeInTheDocument()

  await user.type(screen.getByLabelText('Ara'), 'ASLI')
  expect(screen.getByText('Seçili duruma ve aramaya uyan kullanıcı yok.')).toBeInTheDocument()

  // "ılgaz" is Ilgaz in Turkish lower case only.
  await user.clear(screen.getByLabelText('Ara'))
  await user.type(screen.getByLabelText('Ara'), 'ılgaz')
  expect(screen.getByRole('button', { name: 'Mert Ilgaz' })).toBeInTheDocument()

  await user.clear(screen.getByLabelText('Ara'))
  await user.type(screen.getByLabelText('Ara'), 'ASLI')
  await user.selectOptions(screen.getByLabelText('Durum'), 'Tümü')
  expect(screen.getByRole('button', { name: 'Aslı Demir' })).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Mert Ilgaz' })).not.toBeInTheDocument()
})

test('S-1: an invitation says when its link ended or is gone', async () => {
  const invited = backend.users.find((u) => u.id === 'u-5')
  if (!invited) throw new Error('u-5 missing')
  invited.linkExpired = true
  backend.users.push({ ...invited, id: 'u-9', displayName: 'Ece Su', linkExpiresAt: null })
  const { table } = await openUsers()

  expect(within(table).getByText('Bağlantının süresi doldu')).toBeInTheDocument()
  expect(within(table).getByText('Geçerli bağlantı yok')).toBeInTheDocument()
})

test('S-1: an invited user without a valid link is invited again', async () => {
  const invited = backend.users.find((u) => u.id === 'u-5')
  if (!invited) throw new Error('u-5 missing')
  invited.linkExpiresAt = null
  const { user, table } = await openUsers()

  await user.click(within(table).getByRole('button', { name: 'Mert Ilgaz' }))
  await user.click(screen.getByRole('button', { name: 'Yeniden davet et' }))

  expect(await screen.findByRole('dialog', { name: 'Davet bağlantısı hazır' })).toBeInTheDocument()
  expect(backend.calls).toContain('invitation u-5')
})

test('S-1: a failed list offers a retry with the support code', async () => {
  server.use(
    http.get(
      '*/api/users',
      () => HttpResponse.json({ status: 500, traceId: 'iz-1' }, { status: 500 }),
      {
        once: true,
      },
    ),
  )
  signedInAs('Owner')
  const { user } = renderApp('/ayarlar')

  const alert = await screen.findByRole('alert')
  expect(alert).toHaveTextContent('Kullanıcılar yüklenemedi.')
  expect(alert).toHaveTextContent('iz-1')
  await user.click(within(alert).getByRole('button', { name: 'Tekrar dene' }))
  expect(await screen.findByRole('table', { name: 'Kullanıcılar' })).toBeInTheDocument()
})

test('S-2: a failed background read keeps the open form and what was typed', async () => {
  const { user } = await openUsers()

  await user.click(screen.getByRole('button', { name: 'Davet et' }))
  await user.type(screen.getByLabelText('Ad soyad'), 'Lale Çınar')
  const failed = vi.fn()
  server.use(
    http.get('*/api/users', () => {
      failed()
      return HttpResponse.json({}, { status: 500 })
    }),
  )
  act(() => {
    onlineManager.setOnline(false)
    onlineManager.setOnline(true)
  })
  await waitFor(() => {
    expect(failed).toHaveBeenCalled()
  })
  expect(screen.getByLabelText('Ad soyad')).toHaveValue('Lale Çınar')
  expect(screen.queryByText('Kullanıcılar yüklenemedi.')).not.toBeInTheDocument()
})

test('S-1: a list the server refuses on a later read does not stay on the screen', async () => {
  await openUsers()
  server.use(
    http.get('*/api/users', () =>
      HttpResponse.json({ status: 403, traceId: 'iz-2' }, { status: 403 }),
    ),
  )
  act(() => {
    onlineManager.setOnline(false)
    onlineManager.setOnline(true)
  })
  expect(await screen.findByRole('alert')).toHaveTextContent('iz-2')
  expect(screen.queryByRole('table', { name: 'Kullanıcılar' })).not.toBeInTheDocument()
})

test('AC-2/S-2: inviting creates a waiting user and shows the link once', async () => {
  const { user } = await openUsers()

  await user.click(screen.getByRole('button', { name: 'Davet et' }))
  const form = within(screen.getByRole('form', { name: 'Kullanıcı davet et' }))
  expect(form.getByLabelText('Ad soyad')).toHaveFocus()
  await user.type(form.getByLabelText('Ad soyad'), ' Lale Çınar ')
  await user.type(form.getByLabelText('E-posta'), 'lale@boreas.test')
  await user.selectOptions(form.getByLabelText('Rol'), 'Finans')
  expect(form.getByLabelText('Rol')).toHaveAccessibleDescription(
    'Finans: tahsilat ve giderleri işler, teklifleri okur.',
  )
  await user.click(form.getByRole('button', { name: 'Davet bağlantısı oluştur' }))

  const dialog = await screen.findByRole('dialog', { name: 'Davet bağlantısı hazır' })
  expect(backend.calls).toContain(
    'invite {"displayName":"Lale Çınar","email":"lale@boreas.test","role":"Finance"}',
  )
  await user.click(within(dialog).getByRole('button', { name: 'Kapat' }))
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Davet et' })).toHaveFocus()
  expect(
    await screen.findByRole('heading', { name: 'Kullanıcılar — 3 etkin, 2 davet, 1 kapalı' }),
  ).toBeInTheDocument()
})

test('S-2: every empty field says what is missing; Vazgeç gives focus back', async () => {
  const { user } = await openUsers()

  await user.click(screen.getByRole('button', { name: 'Davet et' }))
  const form = within(screen.getByRole('form', { name: 'Kullanıcı davet et' }))
  await user.click(form.getByRole('button', { name: 'Davet bağlantısı oluştur' }))
  expect(form.getByLabelText('Ad soyad')).toHaveAccessibleDescription('Ad soyad girin.')
  expect(form.getByLabelText('E-posta')).toHaveAccessibleDescription('E-posta girin.')
  expect(form.getByLabelText('Rol')).toHaveAccessibleDescription('Rol seçin.')
  await user.type(form.getByLabelText('E-posta'), 'lale')
  await user.click(form.getByRole('button', { name: 'Davet bağlantısı oluştur' }))
  expect(form.getByLabelText('E-posta')).toHaveAccessibleDescription('Geçerli bir e-posta girin.')

  await user.click(form.getByRole('button', { name: 'Vazgeç' }))
  expect(screen.queryByRole('form', { name: 'Kullanıcı davet et' })).not.toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Davet et' })).toHaveFocus()
  expect(backend.calls.some((c) => c.startsWith('invite'))).toBe(false)
})

test.each(['ASLI@boreas.test', 'biri@kuzey.test'])(
  'AC-3/S-2: the used e-mail %s is refused on the e-mail field with the same words',
  async (email) => {
    const { user } = await openUsers()

    await user.click(screen.getByRole('button', { name: 'Davet et' }))
    const form = within(screen.getByRole('form', { name: 'Kullanıcı davet et' }))
    await user.type(form.getByLabelText('Ad soyad'), 'Lale Çınar')
    await user.type(form.getByLabelText('E-posta'), email)
    await user.selectOptions(form.getByLabelText('Rol'), 'Finans')
    await user.click(form.getByRole('button', { name: 'Davet bağlantısı oluştur' }))

    await waitFor(() => {
      expect(form.getByLabelText('E-posta')).toHaveAccessibleDescription(
        'Bu e-posta kullanılamıyor.',
      )
    })
    expect(form.getByLabelText('E-posta')).toBeInvalid()
    expect(form.getByLabelText('Ad soyad')).toHaveValue('Lale Çınar')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  },
)

test('AC-5/S-6: a closed user is opened again from the panel', async () => {
  const { user, table } = await openUsers()

  await user.click(within(table).getByRole('button', { name: 'Can Toprak' }))
  const panel = within(screen.getByRole('region', { name: 'Can Toprak' }))
  expect(panel.queryByRole('button', { name: 'Rolü değiştir' })).not.toBeInTheDocument()
  await user.click(panel.getByRole('button', { name: 'Yeniden aç' }))

  expect(await panel.findByRole('button', { name: 'Rolü değiştir' })).toBeInTheDocument()
  expect(backend.calls).toContain('reopen u-6')
  expect(screen.getByRole('heading', { level: 2, name: 'Can Toprak' })).toHaveFocus()
  expect(screen.getByText('Can Toprak yeniden açıldı.')).toHaveAttribute('role', 'status')
})

test('S-1: a refused action says why, keeps the panel and reads the list again', async () => {
  server.use(
    http.post('*/api/users/:id/:action', () => {
      const user = backend.users.find((u) => u.id === 'u-2')
      if (user) user.status = 'Closed'
      return HttpResponse.json(
        { status: 409, code: 'user_state', detail: 'Kullanıcının durumu değişmiş.' },
        { status: 409 },
      )
    }),
  )
  const { user, table } = await openUsers()

  await user.click(within(table).getByRole('button', { name: 'Aslı Demir' }))
  await user.click(screen.getByRole('button', { name: 'Parola sıfırlama bağlantısı' }))
  expect(await screen.findByRole('alert')).toHaveTextContent('Kullanıcının durumu değişmiş.')
  expect(await screen.findByRole('button', { name: 'Yeniden aç' })).toBeInTheDocument()
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
})
