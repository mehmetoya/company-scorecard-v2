import { useState } from 'react'
import type { UseQueryResult } from '@tanstack/react-query'
import { shownData } from './shownData'

/**
 * The record a form copies its fields from, once. The form waits for a read that succeeded since the
 * page was opened: a copy left in the cache may be old, and isFetchedAfterMount alone is also true
 * after a failed read. After that a failed read keeps the form with what was typed, while a 403 or
 * 404 takes it away (docs/conventions.md, Known traps).
 */
export function useFormSource<T>(id: string, query: UseQueryResult<T>): T | undefined {
  const [readId, setReadId] = useState<string | null>(null)
  if (readId !== id && query.isSuccess && query.isFetchedAfterMount) setReadId(id)
  return readId === id ? shownData(query) : undefined
}
