import {
  amountToInput,
  formatExact,
  fromKurus,
  parseKurus,
  splitKurus,
  toKurus,
  type KurusCheck,
} from './money'

test.each<[string, string]>([
  ['33.333,33', '33333.33'],
  ['33333,3', '33333.30'],
  ['120.000', '120000.00'],
  [' 1 250 000 ', '1250000.00'],
  ['0,01', '0.01'],
  ['5,', '5.00'],
])('AC-10: "%s" is read as %s', (input, wire) => {
  expect(parseKurus(input)).toMatchObject({ ok: true, wire })
})

test.each<[string, Extract<KurusCheck, { ok: false }>['reason']]>([
  ['', 'required'],
  ['on bin', 'notNumber'],
  ['1.5', 'notNumber'],
  ['12.34,50', 'notNumber'],
  ['0.500', 'notNumber'],
  ['007.000', 'notNumber'],
  ['1200.000', 'notNumber'],
  ['1..000', 'notNumber'],
  ['120.', 'notNumber'],
  ['10,005', 'cents'],
  ['0', 'notPositive'],
  ['0,00', 'notPositive'],
  ['-5', 'notPositive'],
])('AC-5: "%s" is refused (%s)', (input, reason) => {
  expect(parseKurus(input)).toEqual({ ok: false, reason })
})

test('amounts survive the way to kuruş and back, beyond what a number holds', () => {
  for (const value of ['0.01', '33333.33', '999999999999.99', '90071992547409931.07'])
    expect(fromKurus(toKurus(value))).toBe(value)
  expect(toKurus('40000')).toBe(4000000n)
  expect(fromKurus(-5n)).toBe('-0.05')
})

test('AC-10: a plan amount always shows its kuruş', () => {
  expect(formatExact('100000.00')).toBe('₺100.000,00')
  expect(formatExact('33333.34')).toBe('₺33.333,34')
  expect(amountToInput('33333.30')).toBe('33.333,30')
})

test('AC-3: the preview splits as the server does; the remainder is on the last line', () => {
  expect(splitKurus(10000000n, 3).map(fromKurus)).toEqual(['33333.33', '33333.33', '33333.34'])
  for (const months of [1, 2, 7, 60])
    expect(splitKurus(10000001n, months).reduce((a, b) => a + b, 0n)).toBe(10000001n)
})
