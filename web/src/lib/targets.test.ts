import { monthTitle, parseTarget, previewFigures } from './targets'

test.each([
  ['', null],
  ['   ', null],
  ['0', '0'],
  ['000', '0'],
  ['120000', '120000'],
  ['120.000', '120000'],
  ['1.250.000', '1250000'],
  ['120 000', '120000'],
  ['999.999.999.999', '999999999999'],
])('spec 0007 AC-1: %j is read as %j', (input, digits) => {
  expect(parseTarget(input)).toEqual({ ok: true, digits })
})

test.each([
  ['-1', 'negative'],
  ['-1.000,50', 'negative'],
  ['120.000,50', 'cents'],
  ['0,5', 'cents'],
  // A dot that is not a thousands separator is never dropped: 1.5 is not 15.
  ['1.5', 'cents'],
  ['120000.50', 'cents'],
  // The same dot rule as the quote amount (spec 0011, B-23).
  ['0.500', 'notNumber'],
  ['1.00.000', 'notNumber'],
  ['1.5000', 'notNumber'],
  ['120.', 'notNumber'],
  ['yüz kırk', 'notNumber'],
  ['12a', 'notNumber'],
  ['-', 'notNumber'],
  ['1.000.000.000.000', 'tooLarge'],
] as const)('spec 0007 AC-1: %j is refused as %s', (input, reason) => {
  expect(parseTarget(input)).toEqual({ ok: false, reason })
})

const months = (...given: string[]) => Array.from({ length: 12 }, (_, i) => given[i] ?? '')

test('spec 0007 AC-2, AC-3: the preview sums the filled months and compares the typed quarter', () => {
  const figures = previewFigures(months('100.000', '100.000', '120.000', '', '0'), [
    '320.001',
    '',
    '500',
    '',
  ])

  expect(figures).toEqual({
    quarters: [
      { total: '320000.00', difference: '1.00' },
      { total: '0.00', difference: null },
      { total: null, difference: '500.00' },
      { total: null, difference: null },
    ],
    total: '320000.00',
  })
  expect(previewFigures(months('320.001'), ['320.000', '', '', '']).quarters[0]).toEqual({
    total: '320001.00',
    difference: '-1.00',
  })
  expect(previewFigures(months(), ['', '', '', '']).total).toBeNull()
})

test('the preview stays exact beyond what a JavaScript number holds', () => {
  const full = Array.from({ length: 12 }, () => '999999999999')
  expect(previewFigures(full, ['', '', '', '']).total).toBe('11999999999988.00')
})

test('S-4: an unreadable month blanks its quarter and the year, not the other quarters', () => {
  const figures = previewFigures(months('-1', '5', '5', '7'), ['3', '7', '', ''])

  expect(figures.quarters[0]).toEqual({ total: null, difference: null })
  expect(figures.quarters[1]).toEqual({ total: '7.00', difference: null })
  expect(figures.total).toBeNull()
})

test('month titles use Turkish casing', () => {
  expect(monthTitle('2026-12')).toBe('Aralık')
  expect(monthTitle('2026-04')).toBe('Nisan')
  expect(monthTitle('2026-11')).toBe('Kasım')
})
