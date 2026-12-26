import type { Customer } from '../api/types'
import { strings } from '../strings.tr'

const t = strings.customers

const MAX_COUNT = 10
const MAX_LENGTH = 30

/** Two tags that differ only in Turkish upper and lower case are one (spec 0012, R-10). */
export const tagKey = (tag: string) => tag.trim().toLocaleLowerCase('tr-TR')

/** "sanayi, bayi" → its tags, without blanks and repeats, and the rule they break, if any. */
export function parseTags(text: string): { tags: string[]; error?: string } {
  const tags = new Map<string, string>()
  for (const tag of text.split(',').map((part) => part.trim())) {
    if (tag && !tags.has(tagKey(tag))) tags.set(tagKey(tag), tag)
  }
  const list = [...tags.values()]
  if (list.some((tag) => tag.length > MAX_LENGTH)) return { tags: list, error: t.tagTooLong }
  if (list.length > MAX_COUNT) return { tags: list, error: t.tooManyTags }
  return { tags: list }
}

/** Every tag in use once, in Turkish alphabetical order. */
export function tagsInUse(customers: Customer[]): string[] {
  const tags = new Map<string, string>()
  for (const tag of customers.flatMap((c) => c.tags)) {
    if (!tags.has(tagKey(tag))) tags.set(tagKey(tag), tag)
  }
  return [...tags.values()].sort((a, b) => a.localeCompare(b, 'tr-TR'))
}

export const hasTag = (customer: Customer, key: string) =>
  customer.tags.some((tag) => tagKey(tag) === key)
