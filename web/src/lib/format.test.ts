import { formatInstant, formatMoney, initials, monthName, waitLong, waitShort } from './format'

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

test('an instant is shown as the organization’s day and time', () => {
  expect(formatInstant('2026-12-25T13:05:00Z')).toBe('25.12.2026 16.05')
  // After midnight in Istanbul it is already the next day.
  expect(formatInstant('2026-12-25T21:30:00Z')).toBe('26.12.2026 00.30')
})

test.each([
  [42, '42 saniye', '42 sn'],
  [90, '90 saniye', '90 sn'],
  [91, '2 dakika', '2 dk'],
  [3600, '60 dakika', '60 dk'],
  [80_000, '23 saat', '23 sa'],
])('a wait of %i seconds reads %s', (seconds, long, short) => {
  expect(waitLong(seconds)).toBe(long)
  expect(waitShort(seconds)).toBe(short)
})
