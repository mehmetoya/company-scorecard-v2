import { screen, within } from '@testing-library/react'
import { renderApp, signedInAs } from '../test/renderApp'

test('AC-6/R-9, spec 0003 AC-7, spec 0005 AC-7, spec 0007 AC-5, spec 0008 AC-6: the owner sees seven items; Karne, Teklif Hattı, Müşteriler, İşler ve Gelir, Giderler and Hedefler are links, the rest passive', async () => {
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
    'Hedefler',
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
  expect(within(nav).getByRole('link', { name: 'Hedefler' })).toHaveAttribute('href', '/hedefler')
  for (const name of ['Ayarlar']) {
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
  expect(within(nav).queryByText(/Hedefler/)).not.toBeInTheDocument()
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
    expect(within(nav).queryByText(/Hedefler/)).not.toBeInTheDocument()
  },
)

test.each([
  ['/', 'Karne'],
  ['/teklifler', 'Teklif Hattı'],
  ['/teklifler/yeni', 'Teklif Hattı'],
  ['/musteriler', 'Müşteriler'],
  ['/isler', 'İşler ve Gelir'],
  ['/isler/yeni', 'İşler ve Gelir'],
  ['/isler/tahsilat', 'İşler ve Gelir'],
  ['/isler/j-4/plan', 'İşler ve Gelir'],
  ['/giderler', 'Giderler'],
  ['/giderler/yeni', 'Giderler'],
  ['/giderler/e-1/duzenle', 'Giderler'],
])('on %s the menu marks %s, and only it', async (path, name) => {
  signedInAs('Owner')
  renderApp(path)

  const nav = await screen.findByRole('navigation', { name: 'Ana menü' })
  expect(
    within(nav)
      .getAllByRole('link')
      .filter((link) => link.getAttribute('aria-current') === 'page')
      .map((link) => link.textContent),
  ).toEqual([name])
})
