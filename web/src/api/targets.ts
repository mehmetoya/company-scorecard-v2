// Spec 0007: the target calls. Amounts travel as strings, never as numbers.
import { apiGet, apiSend } from './client'
import type { TargetYear, TargetsInput } from './types'

/** The current fiscal year when no year is given. */
export const getTargets = (year: number | null) =>
  apiGet<TargetYear>(`/api/targets${year === null ? '' : `?year=${year}`}`)

export const saveTargets = (input: TargetsInput) =>
  apiSend<TargetYear>('PUT', '/api/targets', input)

export const targetKeys = { year: (year: number | null) => ['targets', year] as const }
