// Spec 0005: the job calls. Amounts travel as strings, months as "YYYY-MM".
import { searchText } from '../lib/search'
import { apiGet, apiSend } from './client'
import type {
  JobDetail,
  JobInput,
  JobList,
  JobStatusFilter,
  OpenableQuote,
  PlanLine,
} from './types'

export interface JobFilters {
  status: JobStatusFilter
  search: string
}

export function getJobs(filters: JobFilters): Promise<JobList> {
  const params = new URLSearchParams()
  if (filters.status !== 'all') params.set('status', filters.status)
  const search = searchText(filters.search)
  if (search) params.set('q', search)
  const query = params.toString()
  return apiGet<JobList>(`/api/jobs${query ? `?${query}` : ''}`)
}

export const getJob = (id: string) => apiGet<JobDetail>(`/api/jobs/${id}`)

export const getOpenableQuotes = () => apiGet<OpenableQuote[]>('/api/jobs/openable-quotes')

export const createJob = (input: JobInput) => apiSend<JobDetail>('POST', '/api/jobs', input)

export const savePlan = (id: string, version: number, lines: PlanLine[]) =>
  apiSend<JobDetail>('PUT', `/api/jobs/${id}/plan`, { version, lines })

export const endJob = (id: string, version: number, lastMonth: string) =>
  apiSend<JobDetail>('POST', `/api/jobs/${id}/end`, { version, lastMonth })

export const completeJob = (id: string, version: number) =>
  apiSend<JobDetail>('POST', `/api/jobs/${id}/complete`, { version })

export const cancelJob = (id: string, version: number) =>
  apiSend<JobDetail>('POST', `/api/jobs/${id}/cancel`, { version })

export const jobKeys = {
  all: ['jobs'] as const,
  list: (filters: JobFilters) => ['jobs', 'list', filters] as const,
  detail: (id: string) => ['jobs', 'detail', id] as const,
  openableQuotes: ['jobs', 'openable-quotes'] as const,
}
