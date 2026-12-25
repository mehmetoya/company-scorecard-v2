import { ApiError } from './client'
import { shownData } from './shownData'

const data = { number: 'TKF-2026-001' }

test('without an error the data is shown', () => {
  expect(shownData({ data, error: null })).toBe(data)
  expect(shownData({ data: undefined, error: null })).toBeUndefined()
})

test.each([403, 404])('a %i takes the data off the screen', (status) => {
  expect(shownData({ data, error: new ApiError(status) })).toBeUndefined()
})

test.each([new ApiError(500), new ApiError(503), new TypeError('Failed to fetch')])(
  'the data stays after %s',
  (error) => {
    expect(shownData({ data, error })).toBe(data)
  },
)
