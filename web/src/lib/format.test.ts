import { formatMoney, initials, monthName } from './format'

test.each([
  ['0.00', '₺0'],
  ['12500.00', '₺12.500'],
  ['1250000.50', '₺1.250.000,50'],
  ['-42.10', '−₺42,10'],
  ['0.1', '₺0,10'],
  // Spec 0005, AC-10: instalments carry kuruş.
  ['33333.33', '₺33.333,33'],
  ['33333.34', '₺33.333,34'],
])('formatMoney(%s) = %s', (input, expected) => {
  expect(formatMoney(input)).toBe(expected)
})

test('month names are Turkish capitals', () => {
  expect(monthName('2026-12')).toBe('ARALIK')
  expect(monthName('2027-08')).toBe('AĞUSTOS')
})

test('initials use Turkish casing', () => {
  expect(initials('ilker şahin')).toBe('İŞ')
})
