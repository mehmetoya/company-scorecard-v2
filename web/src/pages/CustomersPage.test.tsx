import { screen, waitFor, within } from '@testing-library/react'
import { backend } from '../test/handlers'
import { renderApp, signedInAs } from '../test/renderApp'

test('AC-6/S-6: the list shows title, contact and open quotes, with a named edit action', async () => {
  signedInAs('Owner')
  renderApp('/musteriler')

  expect(await screen.findByRole('heading', { level: 1, name: 'Müşteriler' })).toBeInTheDocument()
  expect(
    screen.getByText(
      'Hafif kart: unvan ve isteğe bağlı iletişim. Unvan kurum içinde benzersizdir.',
    ),
  ).toBeInTheDocument()
  const table = await screen.findByRole('table', { name: '3 müşteri' })
  const rows = within(table).getAllByRole('row')
  expect(rows).toHaveLength(4)
  expect(rows[1]).toHaveTextContent('Vega LojistikEce Yılmaz · ece@vega.test1 açık')
  expect(rows[2]).toHaveTextContent('Doruk Gıda—1 açık')
  expect(within(table).getByRole('button', { name: 'Vega Lojistik düzenle' })).toHaveTextContent(
    'Düzenle',
  )
  expect(screen.getByRole('form', { name: 'Yeni müşteri' })).toBeInTheDocument()
})

test('AC-6: a title differing only in case and spaces is refused; a new one is added', async () => {
  signedInAs('Sales')
  const { user } = renderApp('/musteriler')

  const form = within(await screen.findByRole('form', { name: 'Yeni müşteri' }))
  await user.click(form.getByRole('button', { name: 'Müşteriyi kaydet' }))
  expect(form.getByLabelText('Unvan')).toHaveAccessibleDescription('Unvan girin.')

  await user.type(form.getByLabelText('Unvan'), '  VEGA LOJİSTİK ')
  await user.click(form.getByRole('button', { name: 'Müşteriyi kaydet' }))
  expect(await form.findByText('Bu unvanla bir müşteri zaten var.')).toBeInTheDocument()
  expect(form.getByLabelText('Unvan')).toHaveAttribute('aria-invalid', 'true')

  await user.clear(form.getByLabelText('Unvan'))
  await user.type(form.getByLabelText('Unvan'), 'Meridyen Tarım')
  await user.type(form.getByLabelText('E-posta'), 'yanlis')
  await user.click(form.getByRole('button', { name: 'Müşteriyi kaydet' }))
  expect(form.getByLabelText('E-posta')).toHaveAccessibleDescription('Geçerli bir e-posta girin.')

  await user.clear(form.getByLabelText('E-posta'))
  await user.type(form.getByLabelText('E-posta'), 'info@meridyen.test')
  await user.click(form.getByRole('button', { name: 'Müşteriyi kaydet' }))

  expect(await screen.findByRole('table', { name: '4 müşteri' })).toBeInTheDocument()
  expect(screen.getByRole('status')).toHaveTextContent('Meridyen Tarım kaydedildi.')
  expect(backend.calls).toContain(
    'customer {"title":"Meridyen Tarım","contactName":null,"email":"info@meridyen.test","phone":null}',
  )
})

test('AC-6: editing a customer fills the card and saves the change', async () => {
  signedInAs('Owner')
  const { user } = renderApp('/musteriler')

  await user.click(await screen.findByRole('button', { name: 'Doruk Gıda düzenle' }))
  const form = within(screen.getByRole('form', { name: 'Müşteriyi düzenle' }))
  expect(form.getByLabelText('Unvan')).toHaveValue('Doruk Gıda')
  await user.type(form.getByLabelText('Telefon'), '0212 555 00 00')
  await user.click(form.getByRole('button', { name: 'Müşteriyi kaydet' }))

  await waitFor(() => {
    expect(screen.getAllByRole('row')[2]).toHaveTextContent('Doruk Gıda0212 555 00 001 açık')
  })
  expect(screen.getByRole('form', { name: 'Yeni müşteri' })).toBeInTheDocument()
})

test('AC-7: finance reads customers without a way to change them', async () => {
  signedInAs('Finance')
  renderApp('/musteriler')

  expect(await screen.findByRole('table', { name: '3 müşteri' })).toBeInTheDocument()
  expect(screen.queryByRole('form')).not.toBeInTheDocument()
  expect(screen.queryByRole('button', { name: /düzenle/ })).not.toBeInTheDocument()
})

test('AC-7: a viewer may not open customers', async () => {
  signedInAs('Viewer')
  renderApp('/musteriler')

  expect(
    await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
  ).toBeInTheDocument()
})
