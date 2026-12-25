// Spec 0008: the expense and projection calls. Amounts travel as strings, months as "YYYY-MM".
import { apiGet, apiSend } from './client'
import type {
  ExpenseCategory,
  ExpenseDetail,
  ExpenseInput,
  ExpenseList,
  ProjectionSummary,
} from './types'

export function getExpenses(month: string, categoryId: string): Promise<ExpenseList> {
  const params = new URLSearchParams({ month })
  if (categoryId) params.set('categoryId', categoryId)
  return apiGet<ExpenseList>(`/api/expenses?${params.toString()}`)
}

export const getExpense = (id: string) => apiGet<ExpenseDetail>(`/api/expenses/${id}`)

export const createExpense = (input: ExpenseInput) =>
  apiSend<ExpenseDetail>('POST', '/api/expenses', input)

export const updateExpense = (id: string, version: number, input: ExpenseInput) =>
  apiSend<ExpenseDetail>('PUT', `/api/expenses/${id}`, { version, ...input })

export const deleteExpense = (id: string, version: number) =>
  apiSend<{ id: string }>('POST', `/api/expenses/${id}/delete`, { version })

export const getCategories = () => apiGet<ExpenseCategory[]>('/api/expense-categories')

export const addCategory = (name: string) =>
  apiSend<ExpenseCategory>('POST', '/api/expense-categories', { name })

export const getProjection = () => apiGet<ProjectionSummary>('/api/scorecard/projection')

export const expenseKeys = {
  all: ['expenses'] as const,
  list: (month: string, categoryId: string) => ['expenses', 'list', month, categoryId] as const,
  detail: (id: string) => ['expenses', 'detail', id] as const,
  categories: ['expense-categories'] as const,
}

/** Under the scorecard's own key, so whatever refreshes the scorecard refreshes the projection too. */
export const projectionKey = ['scorecard', 'projection'] as const
