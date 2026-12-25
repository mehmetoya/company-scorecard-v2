import { render, screen } from '@testing-library/react'
import { Root } from './Root'
import { PUBLIC_KEY, backend, samplePublicQuote } from './test/handlers'

afterEach(() => {
  window.history.replaceState(null, '', '/')
})

test('S-3: the customer page opens without looking for a session or loading anything internal', async () => {
  backend.publicQuote = samplePublicQuote()
  window.history.replaceState(null, '', `/onay#${PUBLIC_KEY}`)
  render(<Root />)

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Paketleme Hattı Otomasyonu' }),
  ).toBeInTheDocument()
  expect(backend.calls).toEqual(['public-quote'])
  expect(screen.queryByRole('navigation')).not.toBeInTheDocument()
})

test('every other path opens the internal application, which asks for a sign-in', async () => {
  render(<Root />)

  expect(await screen.findByRole('button', { name: /Giriş yap/ })).toBeInTheDocument()
  expect(backend.calls).toContain('refresh')
  expect(backend.calls).not.toContain('public-quote')
})
