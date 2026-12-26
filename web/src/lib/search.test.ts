import { searchText } from './search'

test('B-32: control characters become one space, and every other character is sent as typed', () => {
  expect(searchText(' TKF\t\u0000 Vega\r\n')).toBe('TKF Vega')
  // A title pasted from Word keeps its no-break space, so a search for it must keep it too.
  expect(searchText('Vega\u00a0Lojistik')).toBe('Vega\u00a0Lojistik')
})
