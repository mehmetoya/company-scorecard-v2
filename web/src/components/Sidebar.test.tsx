import { screen, within } from '@testing-library/react'
import { renderApp, signedInAs } from '../test/renderApp'

test('AC-6/R-9: the owner sees six items; all but Karne are passive and marked "yakında"', async () => {
  signedInAs('Owner')
  renderApp('/')

  const nav = await screen.findByRole('navigation', { name: 'Ana menü' })
  expect(within(nav).getAllByRole('listitem')).toHaveLength(6)
  expect(within(nav).getByRole('link', { name: 'Karne' })).toHaveAttribute('aria-current', 'page')
  for (const name of ['Teklif Hattı', 'İşler ve Gelir', 'Giderler', 'Hedefler', 'Ayarlar']) {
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
})

test.each([
  ['Sales', 3],
  ['Finance', 4],
] as const)('the %s role sees %i items', async (role, count) => {
  signedInAs(role)
  renderApp('/')

  const nav = await screen.findByRole('navigation', { name: 'Ana menü' })
  expect(within(nav).getAllByRole('listitem')).toHaveLength(count)
})
