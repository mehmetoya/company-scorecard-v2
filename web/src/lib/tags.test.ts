import type { Customer } from '../api/types'
import { hasTag, parseTags, tagKey, tagsInUse } from './tags'

const customer = (...tags: string[]): Customer => ({
  id: tags.join(),
  title: 'Vega',
  contactName: null,
  email: null,
  phone: null,
  openQuoteCount: 0,
  tags,
})

test('AC-9: tags are split at commas, trimmed, and repeated ones by Turkish case are one', () => {
  expect(parseTags(' Işık , bayi,, ışık,İHRACAT, ihracat ')).toEqual({
    tags: ['Işık', 'bayi', 'İHRACAT'],
  })
  expect(parseTags('  ')).toEqual({ tags: [] })
})

test('AC-9: ten tags of 30 characters are the limit', () => {
  const ten = Array.from({ length: 10 }, (_, i) => `etiket ${i}`)
  expect(parseTags([...ten, 'ETİKET 1'].join(',')).error).toBeUndefined()
  expect(parseTags([...ten, 'fazla'].join(',')).error).toBe('En çok 10 etiket eklenebilir.')
  expect(parseTags('a'.repeat(30)).error).toBeUndefined()
  expect(parseTags('a'.repeat(31)).error).toBe('Bir etiket en çok 30 karakter olabilir.')
})

test('AC-9: the filter lists every tag once and finds it in any case', () => {
  const list = [customer('sanayi', 'çelik'), customer('SANAYİ', 'bayi'), customer()]
  expect(tagsInUse(list)).toEqual(['bayi', 'çelik', 'sanayi'])
  expect(list.map((c) => hasTag(c, tagKey('Sanayi')))).toEqual([true, true, false])
})
