// Spec 0003: the customer and quote calls. Amounts travel as strings, never as numbers.
import type { QueryClient } from '@tanstack/react-query'
import { searchText } from '../lib/search'
import { ApiError, apiGet, apiSend } from './client'
import type {
  Assignee,
  CreatedApprovalLink,
  Customer,
  CustomerInput,
  LossReason,
  Pipeline,
  QuoteDetail,
  QuoteInput,
  QuoteOutcome,
  RevenuePlanInput,
  RevisionInput,
  StatusFilter,
} from './types'

export interface PipelineFilters {
  status: StatusFilter
  responsible: string
  search: string
}

export function getPipeline(filters: PipelineFilters): Promise<Pipeline> {
  const params = new URLSearchParams()
  if (filters.status !== 'all') params.set('status', filters.status)
  if (filters.responsible) params.set('responsible', filters.responsible)
  const search = searchText(filters.search)
  if (search) params.set('q', search)
  const query = params.toString()
  return apiGet<Pipeline>(`/api/quotes${query ? `?${query}` : ''}`)
}

export const getQuote = (id: string) => apiGet<QuoteDetail>(`/api/quotes/${id}`)

export const createQuote = (input: QuoteInput) => apiSend<QuoteDetail>('POST', '/api/quotes', input)

export const updateDraft = (id: string, version: number, input: QuoteInput) =>
  apiSend<QuoteDetail>('PUT', `/api/quotes/${id}`, { ...input, version })

export const sendQuote = (id: string, version: number) =>
  apiSend<QuoteDetail>('POST', `/api/quotes/${id}/send`, { version })

export const addRevision = (id: string, version: number, input: RevisionInput) =>
  apiSend<QuoteDetail>('POST', `/api/quotes/${id}/revisions`, { ...input, version })

export const updateRevision = (id: string, version: number, input: RevisionInput) =>
  apiSend<QuoteDetail>('PUT', `/api/quotes/${id}/revisions/current`, { ...input, version })

export const closeQuote = (
  id: string,
  version: number,
  outcome: QuoteOutcome,
  lossReason: LossReason | null,
  /** Won only; without one the server plans the whole amount in the current month (spec 0005). */
  plan?: RevenuePlanInput,
) => apiSend<QuoteDetail>('POST', `/api/quotes/${id}/close`, { version, outcome, lossReason, plan })

export const getAssignees = () => apiGet<Assignee[]>('/api/quotes/assignees')

export const assignQuote = (id: string, version: number, userId: string) =>
  apiSend<QuoteDetail>('POST', `/api/quotes/${id}/assign`, { version, userId })

/** Spec 0009: a new customer link ends the one before it. */
export const createApprovalLink = (id: string) =>
  apiSend<CreatedApprovalLink>('POST', `/api/quotes/${id}/approval-link`, {})

/** Someone else changed or closed the quote: what is on the screen is old, so read it again (B-25). */
export function rereadQuoteIfStale(queryClient: QueryClient, error: unknown) {
  if (error instanceof ApiError && (error.status === 409 || error.status === 404))
    void queryClient.invalidateQueries({ queryKey: quoteKeys.all })
}

/** With `linkId` only that link ends; one that replaced it meanwhile stays (B-45). */
export const revokeApprovalLink = (id: string, linkId?: string) =>
  apiSend<QuoteDetail>('POST', `/api/quotes/${id}/approval-link/revoke`, { linkId })

export const getCustomers = () => apiGet<Customer[]>('/api/customers')

export const createCustomer = (input: CustomerInput) =>
  apiSend<Customer>('POST', '/api/customers', input)

export const updateCustomer = (id: string, input: CustomerInput) =>
  apiSend<Customer>('PUT', `/api/customers/${id}`, input)

/** React Query keys: the pipeline is never cached between visits (R-5), only within one screen. */
export const quoteKeys = {
  pipeline: (filters: PipelineFilters) => ['quotes', 'pipeline', filters] as const,
  detail: (id: string) => ['quotes', 'detail', id] as const,
  assignees: ['quotes', 'assignees'] as const,
  all: ['quotes'] as const,
  customers: ['customers'] as const,
}
