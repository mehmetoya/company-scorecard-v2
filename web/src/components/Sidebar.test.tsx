import { screen, within } from '@testing-library/react'
import { renderApp, signedInAs } from '../test/renderApp'

test('AC-6/R-9, spec 0003 AC-7: the owner sees seven items; Karne, Teklif Hattı, Müşteriler, İşler (spec 0005) and Giderler (spec 0008) are links, the rest passive', async () => {
  signedInAs('Owner')
  renderApp('/')

  const nav = await screen.findByRole('navigation', { name: 'Ana menü' })
  const items = within(nav).getAllByRole('listitem')
  expect(items).toHaveLength(7)
  // Design order: Karne, Teklif Hattı, Müşteriler, then the sections still to come.
  expect(items.map((item) => item.textContent)).toEqual([
    'Karne',
    'Teklif Hattı',
    'Müşteriler',
    'İşler ve Gelir',
    'Giderler',
    'Hedefler yakında',
    'Ayarlar yakında',
  ])
  expect(within(nav).getByRole('link', { name: 'Karne' })).toHaveAttribute('aria-current', 'page')
  expect(within(nav).getByRole('link', { name: 'Teklif Hattı' })).toHaveAttribute(
    'href',
    '/teklifler',
  )
  expect(within(nav).getByRole('link', { name: 'Müşteriler' })).toHaveAttribute(
    'href',
    '/musteriler',
  )
  expect(within(nav).getByRole('link', { name: 'İşler ve Gelir' })).toHaveAttribute(
    'href',
    '/isler',
  )
  expect(within(nav).getByRole('link', { name: 'Giderler' })).toHaveAttribute('href', '/giderler')
  for (const name of ['Hedefler', 'Ayarlar']) {
    const item = within(nav).getByRole('button', { name: `${name} yakında` })
    expect(item).toBeDisabled()
  }
  expect(within(nav).getByText(/Boreas Mühendislik A\.Ş\./)).toBeInTheDocument()
})

test('AC-6/R-9: the viewer sees Karne only', async () => {
  signedInAs('Viewer')
  renderApp('/')

  const nav = await screen.findByRole('navigation', { name: 'Ana menü' })
  expect(within(nav).getAllByRole('listitem')).toHaveLength(1)
  expect(within(nav).getByRole('link', { name: 'Karne' })).toBeInTheDocument()
  expect(within(nav).queryByText('Teklif Hattı')).not.toBeInTheDocument()
  expect(within(nav).queryByText('Müşteriler')).not.toBeInTheDocument()
})

test.each([
  ['Sales', 4],
  ['Finance', 5],
] as const)(
  'the %s role sees %i items, Teklif Hattı and Müşteriler among them',
  async (role, count) => {
    signedInAs(role)
    renderApp('/')

    const nav = await screen.findByRole('navigation', { name: 'Ana menü' })
    expect(within(nav).getAllByRole('listitem')).toHaveLength(count)
    expect(within(nav).getByRole('link', { name: 'Teklif Hattı' })).toBeInTheDocument()
    expect(within(nav).getByRole('link', { name: 'Müşteriler' })).toBeInTheDocument()
  },
)
