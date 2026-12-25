import { addMonths, currentPeriod, formatPeriod, monthsBetween, periodRange } from './period'

test('the current month is the one in Istanbul', () => {
  expect(currentPeriod(new Date('2026-12-31T20:59:59Z'))).toBe('2026-12')
  expect(currentPeriod(new Date('2026-12-31T21:00:00Z'))).toBe('2027-01')
})

test('months are added and counted across years', () => {
  expect(addMonths('2026-12', 1)).toBe('2027-01')
  expect(addMonths('2026-12', 12)).toBe('2027-12')
  expect(addMonths('2027-01', -1)).toBe('2026-12')
  expect(monthsBetween('2026-11', '2027-02')).toBe(3)
  expect(monthsBetween('2027-02', '2026-11')).toBe(-3)
})

test('a range holds both ends and is empty when it runs backwards', () => {
  expect(periodRange('2026-11', '2027-01')).toEqual(['2026-11', '2026-12', '2027-01'])
  expect(periodRange('2027-01', '2026-11')).toEqual([])
})

test('a month reads in Turkish', () => {
  expect(formatPeriod('2026-12')).toBe('Aralık 2026')
  expect(formatPeriod('2027-08')).toBe('Ağustos 2027')
})
