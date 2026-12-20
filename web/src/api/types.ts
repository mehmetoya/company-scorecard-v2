// Wire types of the internal API. Money travels as a decimal string and is never parsed into a number.
export type Role = 'Owner' | 'Sales' | 'Finance' | 'Viewer'

export type Money = string

export interface Me {
  userId: string
  displayName: string
  role: Role
  organizationName: string
}

export interface MonthPoint {
  period: string
  target: Money | null
  actual: Money
}

export interface OverdueItem {
  jobTitle: string
  period: string
  amount: Money
  daysOverdue: number
}

export interface ExpenseShare {
  category: string
  amount: Money
}

export interface ScorecardSummary {
  organizationName: string
  quarterLabel: string
  month: string
  quarterTarget: Money | null
  quarterActual: Money
  openPipeline: Money
  openQuoteCount: number
  monthIncome: Money
  monthExpense: Money
  monthNet: Money
  overdue: Money
  overdueCount: number
  lastSixMonths: MonthPoint[]
  overdueItems: OverdueItem[]
  expenseBreakdown: ExpenseShare[]
}
