import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router'
import { ApiError, SessionExpiredError } from '../api/client'
import {
  createExpense,
  expenseKeys,
  getCategories,
  getExpense,
  updateExpense,
} from '../api/expenses'
import { shownData } from '../api/shownData'
import type { ExpenseCategory, ExpenseDetail, ExpenseRecurrence } from '../api/types'
import { AppShell } from '../components/AppShell'
import { CategoryDialog } from '../components/CategoryDialog'
import { loadFailedText } from '../components/LoadFailed'
import { MonthSelect } from '../components/MonthSelect'
import { formatMoney } from '../lib/format'
import { parseKurus } from '../lib/money'
import { addMonths, currentPeriod, formatPeriod } from '../lib/period'
import { strings } from '../strings.tr'

const t = strings.expenseForm

/** How far ahead a series' last month can be picked. */
const LAST_MONTH_RANGE = 60

const fields = ['date', 'categoryId', 'amount', 'description', 'lastMonth'] as const
type Field = (typeof fields)[number]
type Values = Record<Field, string> & { recurrence: ExpenseRecurrence }
type Errors = Partial<Record<Field, string>>

const monthOf = (date: string) => date.slice(0, 7)

function check(values: Values): Errors {
  const errors: Errors = {}
  if (!values.date) errors.date = t.dateRequired
  if (!values.categoryId) errors.categoryId = t.categoryRequired
  const amount = parseKurus(values.amount)
  if (!amount.ok) errors.amount = t.amountErrors[amount.reason]
  if (values.description.trim().length > 500) errors.description = t.descriptionTooLong
  if (
    values.recurrence === 'Monthly' &&
    values.lastMonth &&
    values.date &&
    values.lastMonth < monthOf(values.date)
  )
    errors.lastMonth = t.lastBeforeFirst
  return errors
}

function serverErrors(error: ApiError): Errors {
  const errors: Errors = {}
  for (const field of fields) {
    const message = error.fields[field]?.[0]
    if (message) errors[field] = message
  }
  return errors
}

function ExpenseForm({
  expense: opened,
  categories,
  listMonth,
}: {
  expense: ExpenseDetail | null
  categories: ExpenseCategory[]
  listMonth: string
}) {
  // The fields are a copy, so the id, version and series saved with them come from the same copy: a
  // newer expense read meanwhile must end in a 409, not in these fields replacing it (R-6).
  const [expense] = useState(opened)
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const category = useRef<HTMLSelectElement>(null)
  const addButton = useRef<HTMLButtonElement>(null)
  const [adding, setAdding] = useState(false)
  const [values, setValues] = useState<Values>({
    date: expense?.date ?? '',
    categoryId: expense?.categoryId ?? '',
    amount: expense ? formatMoney(expense.amount).replace('₺', '') : '',
    description: expense?.description ?? '',
    recurrence: expense?.recurrence ?? 'None',
    lastMonth: expense?.lastMonth ?? '',
  })
  const [errors, setErrors] = useState<Errors>({})
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const errorCount = Object.keys(errors).length
  const series = expense?.recurrence === 'Monthly'
  const now = currentPeriod()
  // While the year is being typed the date is already a date, of year 2 or 202 (R-1: 2000 to 2099).
  const firstMonth = /^20\d{2}-/.test(values.date) ? monthOf(values.date) : now

  const set = (change: Partial<Values>) => setValues({ ...values, ...change })

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    const found = check(values)
    setErrors(found)
    setFailure(null)
    if (Object.keys(found).length > 0) return
    const amount = parseKurus(values.amount)
    const input = {
      date: values.date,
      categoryId: values.categoryId,
      amount: amount.ok ? amount.wire : values.amount,
      description: values.description.trim() || null,
      recurrence: values.recurrence,
      lastMonth: values.recurrence === 'Monthly' && values.lastMonth ? values.lastMonth : null,
    }
    setBusy(true)
    try {
      const saved = expense
        ? await updateExpense(expense.id, expense.version, input)
        : await createExpense(input)
      void queryClient.invalidateQueries({ queryKey: ['scorecard'] })
      await queryClient.invalidateQueries({ queryKey: expenseKeys.all })
      // A series edited from one of its months goes back there; anything else to its own month.
      const back = saved.recurrence === 'Monthly' && series && listMonth
      navigate(`/giderler?ay=${back || monthOf(saved.date)}`)
    } catch (error) {
      const refused = error instanceof ApiError ? serverErrors(error) : {}
      if (Object.keys(refused).length > 0) setErrors(refused)
      else if (expense && error instanceof ApiError && error.status === 404)
        setFailure(strings.expenses.gone)
      else
        setFailure(
          error instanceof ApiError && error.status === 409 ? (error.detail ?? t.failed) : t.failed,
        )
    } finally {
      setBusy(false)
    }
  }

  const invalid = (field: Field) => ({
    'aria-invalid': errors[field] ? true : undefined,
    'aria-describedby': errors[field] ? `${field}-error` : undefined,
  })
  const error = (field: Field) =>
    errors[field] && (
      <span id={`${field}-error`} className="field-error">
        {errors[field]}
      </span>
    )

  return (
    <>
      <form className="panel form-panel form-wide" noValidate onSubmit={(e) => void submit(e)}>
        {series && (
          <div role="note" className="alert alert-warning">
            {t.seriesWarning}
          </div>
        )}
        {errorCount > 0 && (
          <div role="alert" className="alert alert-error">
            {t.summary(errorCount)}
          </div>
        )}
        {failure && (
          <div role="alert" className="alert alert-error">
            {failure}
          </div>
        )}
        <div className="form-row form-row-top">
          <div className="field grow">
            <label htmlFor="date">{t.date}</label>
            <input
              id="date"
              type="date"
              value={values.date}
              onChange={(e) => set({ date: e.target.value })}
              {...invalid('date')}
            />
            {error('date')}
          </div>
          <div className="grow">
            <div className="field">
              <label htmlFor="categoryId">{t.category}</label>
              <select
                ref={category}
                id="categoryId"
                value={values.categoryId}
                onChange={(e) => set({ categoryId: e.target.value })}
                {...invalid('categoryId')}
              >
                <option value="">{t.categoryPlaceholder}</option>
                {categories.map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.name}
                  </option>
                ))}
              </select>
              {error('categoryId')}
            </div>
            <button
              ref={addButton}
              type="button"
              className="link-button"
              onClick={() => setAdding(true)}
            >
              {t.addCategory}
            </button>
          </div>
        </div>
        <div className="field field-half">
          <label htmlFor="amount">{t.amount}</label>
          <input
            id="amount"
            className="num"
            inputMode="decimal"
            value={values.amount}
            onChange={(e) => set({ amount: e.target.value })}
            {...invalid('amount')}
          />
          {error('amount')}
        </div>
        <div className="field">
          <label htmlFor="description">{t.description}</label>
          <textarea
            id="description"
            rows={2}
            value={values.description}
            onChange={(e) => set({ description: e.target.value })}
            {...invalid('description')}
          />
          {error('description')}
        </div>
        <fieldset className="choice">
          <legend>{t.recurrence}</legend>
          {(['None', 'Monthly'] as const).map((recurrence) => (
            <label key={recurrence} className="choice-item">
              <input
                type="radio"
                name="recurrence"
                checked={values.recurrence === recurrence}
                onChange={() => set({ recurrence })}
              />
              {t.recurrences[recurrence]}
            </label>
          ))}
        </fieldset>
        {values.recurrence === 'Monthly' && (
          <div className="field-half">
            <MonthSelect
              id="lastMonth"
              label={t.lastMonth}
              value={values.lastMonth}
              emptyLabel={t.noLastMonth}
              from={firstMonth}
              to={addMonths(firstMonth > now ? firstMonth : now, LAST_MONTH_RANGE)}
              error={errors.lastMonth}
              onChange={(lastMonth) => set({ lastMonth })}
            />
          </div>
        )}
        <div className="actions">
          <button type="submit" className="button-primary" aria-disabled={busy ? true : undefined}>
            {busy ? t.saving : series ? t.saveSeries : t.save}
          </button>
          <Link
            to={listMonth ? `/giderler?ay=${listMonth}` : '/giderler'}
            className="button-secondary button-tall"
          >
            {t.cancel}
          </Link>
        </div>
      </form>
      {adding && (
        <CategoryDialog
          existing={categories}
          onAdded={(added) => {
            queryClient.setQueryData<ExpenseCategory[]>(expenseKeys.categories, (old) => [
              ...(old ?? []),
              added,
            ])
            setAdding(false)
            set({ categoryId: added.id })
            category.current?.focus()
          }}
          onClose={() => {
            setAdding(false)
            addButton.current?.focus()
          }}
        />
      )}
    </>
  )
}

/** S-3, S-4, S-5 (spec 0008, R-1…R-3): a new expense, or an existing one with all of its months. */
export function ExpenseFormPage() {
  const { id } = useParams()
  const [params] = useSearchParams()
  const listMonth = params.get('ay') ?? ''
  const categories = useQuery({ queryKey: expenseKeys.categories, queryFn: getCategories })
  const expense = useQuery({
    queryKey: expenseKeys.detail(id ?? ''),
    queryFn: () => getExpense(id ?? ''),
    enabled: id !== undefined,
    staleTime: 0,
    gcTime: 0,
  })
  const offered = shownData(categories)
  const found = shownData(expense) ?? null
  // Only what is missing stops the page: a failed re-read must not take the open form away.
  const failed = (!offered && categories.error) || (!found && expense.error)

  let body
  if (failed) {
    const missing = failed instanceof ApiError && failed.status === 404
    body =
      failed instanceof SessionExpiredError ? null : (
        <div role="alert" className="panel panel-center panel-error">
          <h2 className="panel-title-sm">
            {missing ? t.notFound : loadFailedText(t.loadFailed, failed)}
          </h2>
          <Link to="/giderler" className="button-secondary button-tall">
            {t.back}
          </Link>
        </div>
      )
  } else if (!offered || (id !== undefined && !found)) {
    body = (
      <p role="status" className="small muted">
        {t.loading}
      </p>
    )
  } else {
    body = <ExpenseForm expense={found} categories={offered} listMonth={listMonth} />
  }

  return (
    <AppShell title={strings.sections.giderler}>
      <div className="page-head">
        <h1 className="page-title">{id === undefined ? t.newTitle : t.editTitle}</h1>
        <p className="small muted">
          {id === undefined
            ? t.newNote
            : found &&
              [
                found.description,
                found.categoryName,
                found.recurrence === 'Monthly' && t.since(formatPeriod(monthOf(found.date))),
              ]
                .filter(Boolean)
                .join(' · ')}
        </p>
      </div>
      {body}
    </AppShell>
  )
}
