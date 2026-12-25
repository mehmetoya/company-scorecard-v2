import { screen, waitFor } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'
import { server } from '../test/server'

beforeEach(() => {
  backend.links = { 'davet-anahtari': 'u-5', 'sifre-anahtari': 'u-2' }
})

test('AC-2/S-4: the invitee reads who invited them where, sets a password and signs in', async () => {
  const { user, router } = renderApp('/davet#davet-anahtari')

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Parolanızı belirleyin' }),
  ).toBeInTheDocument()
  expect(
    screen.getByText(
      'Selim Boreas sizi Boreas Mühendislik A.Ş. kurumuna davet etti. Rolünüz: Görüntüleyici.',
    ),
  ).toBeInTheDocument()
  expect(screen.getByLabelText('E-posta')).toHaveValue('mert@boreas.test')
  expect(screen.getByLabelText('E-posta')).toHaveAttribute('readonly')
  expect(screen.getByLabelText('Yeni parola')).toHaveAccessibleDescription('En az 10 karakter.')

  await user.type(screen.getByLabelText('Yeni parola'), '1234567890')
  await user.type(screen.getByLabelText('Yeni parola, tekrar'), '1234567890')
  await user.click(screen.getByRole('button', { name: 'Hesabı etkinleştir' }))

  await waitFor(() => {
    expect(router.state.location.pathname).toBe('/giris')
  })
  expect(router.state.location.hash).toBe('')
  expect(backend.calls).toContain('set-password davet-anahtari 1234567890')
})

test('AC-2/S-4: nine characters or a different repeat never reach the server', async () => {
  const { user } = renderApp('/davet#davet-anahtari')

  await user.type(await screen.findByLabelText('Yeni parola'), '123456789')
  await user.type(screen.getByLabelText('Yeni parola, tekrar'), '123456789')
  await user.click(screen.getByRole('button', { name: 'Hesabı etkinleştir' }))
  expect(screen.getByLabelText('Yeni parola')).toHaveAccessibleDescription(
    'Parola en az 10 karakter olmalı. En az 10 karakter.',
  )

  await user.type(screen.getByLabelText('Yeni parola'), '0')
  await user.click(screen.getByRole('button', { name: 'Hesabı etkinleştir' }))
  expect(screen.getByLabelText('Yeni parola')).toBeValid()
  expect(screen.getByLabelText('Yeni parola, tekrar')).toHaveAccessibleDescription(
    'Parolalar aynı değil.',
  )
  expect(backend.calls.some((c) => c.startsWith('set-password'))).toBe(false)
})

test('AC-6/S-4: a reset says other sessions end; whoever is signed in here leaves', async () => {
  signedInAs('Owner')
  const { user, router } = renderApp('/parola-sifirla#sifre-anahtari')

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Yeni parola belirleyin' }),
  ).toBeInTheDocument()
  expect(
    screen.getByText('Kaydedince diğer cihazlardaki oturumlarınız kapanır.'),
  ).toBeInTheDocument()
  await user.type(screen.getByLabelText('Yeni parola'), 'yeni-parola-1')
  await user.type(screen.getByLabelText('Yeni parola, tekrar'), 'yeni-parola-1')
  await user.click(screen.getByRole('button', { name: 'Parolayı değiştir' }))

  await waitFor(() => {
    expect(router.state.location.pathname).toBe('/giris')
  })
  expect(await screen.findByRole('button', { name: 'Giriş yap' })).toBeInTheDocument()
  expect(backend.cookie).toBe(false)
})

test.each(['/davet#bilinmeyen', '/davet', '/parola-sifirla#bilinmeyen'])(
  'AC-2, AC-8/S-5: %s reads as an invalid or expired link',
  async (path) => {
    const { user, router } = renderApp(path)

    const heading = await screen.findByRole('heading', {
      level: 1,
      name: 'Bağlantı geçersiz ya da süresi dolmuş',
    })
    // The focus comes in an effect, so a slow machine can show the heading a moment before it.
    await waitFor(() => expect(heading).toHaveFocus())
    expect(
      screen.getByText(
        'Bağlantılar tek kullanımlıktır. Kurum sahibinizden yeni bir bağlantı isteyin.',
      ),
    ).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Giriş sayfasına git' }))
    expect(router.state.location.pathname).toBe('/giris')
  },
)

test('AC-2/S-5: a link used elsewhere while the form was open reads as invalid', async () => {
  const { user } = renderApp('/davet#davet-anahtari')

  await user.type(await screen.findByLabelText('Yeni parola'), '1234567890')
  await user.type(screen.getByLabelText('Yeni parola, tekrar'), '1234567890')
  backend.links = {}
  await user.click(screen.getByRole('button', { name: 'Hesabı etkinleştir' }))
  expect(
    await screen.findByRole('heading', { name: 'Bağlantı geçersiz ya da süresi dolmuş' }),
  ).toBeInTheDocument()
})

test('AC-8: the rate limit is not an invalid link; trying again opens the form', async () => {
  backend.retryAfter = 30
  const { user } = renderApp('/davet#davet-anahtari')

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Çok fazla istek. 30 saniye sonra tekrar deneyin.',
  )
  backend.retryAfter = null
  await user.click(screen.getByRole('button', { name: 'Tekrar dene' }))
  expect(await screen.findByRole('heading', { name: 'Parolanızı belirleyin' })).toBeInTheDocument()
})

test('S-4: a server failure keeps the form and the link', async () => {
  server.use(http.post('*/api/auth/password', () => HttpResponse.json({}, { status: 500 })))
  const { user } = renderApp('/davet#davet-anahtari')

  await user.type(await screen.findByLabelText('Yeni parola'), '1234567890')
  await user.type(screen.getByLabelText('Yeni parola, tekrar'), '1234567890')
  await user.click(screen.getByRole('button', { name: 'Hesabı etkinleştir' }))
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Şu an yapılamadı. Biraz sonra tekrar deneyin.',
  )
  expect(screen.getByLabelText('Yeni parola')).toHaveValue('1234567890')
})

test.each([
  ['/davet#davet-anahtari', 'Hesabı etkinleştir'],
  ['/parola-sifirla#sifre-anahtari', 'Parolayı değiştir'],
])('B-37: %s — the sign-in page says that the password was saved', async (path, submit) => {
  const { user } = renderApp(path)
  await user.type(await screen.findByLabelText('Yeni parola'), 'yeni-parola-1')
  await user.type(screen.getByLabelText('Yeni parola, tekrar'), 'yeni-parola-1')
  await user.click(screen.getByRole('button', { name: submit }))

  const saved = await screen.findByText('Parolanız kaydedildi, giriş yapın.')
  expect(saved).toHaveAttribute('role', 'status')

  // The answer to the next attempt takes its place.
  await user.type(screen.getByLabelText('E-posta'), 'mert@boreas.test')
  await user.type(screen.getByLabelText('Parola'), 'yanlış-parola')
  await user.click(screen.getByRole('button', { name: 'Giriş yap' }))
  expect(await screen.findByRole('alert')).toBeInTheDocument()
  expect(saved).not.toBeInTheDocument()
})

test('B-37: the sign-in page says nothing about a password by itself', async () => {
  renderApp('/giris')
  expect(await screen.findByRole('button', { name: 'Giriş yap' })).toBeInTheDocument()
  expect(screen.queryByText('Parolanız kaydedildi, giriş yapın.')).not.toBeInTheDocument()
})
