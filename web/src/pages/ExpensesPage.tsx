import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { ApiError, SessionExpiredError } from '../api/client'
import { deleteExpense, expenseKeys, getCategories, getExpenses } from '../api/expenses'
import { shownData } from '../api/shownData'
import type { ExpenseList, ExpenseRow } from '../api/types'
import { AppShell } from '../components/AppShell'
import { ConfirmDialog } from '../components/ConfirmDialog'
import { MonthSelect } from '../components/MonthSelect'
import { StaleNotice } from '../components/StaleNotice'
import { formatDate, formatMoney } from '../lib/format'
import { addMonths, currentPeriod, formatPeriod } from '../lib/period'
import { strings } from '../strings.tr'

const t = strings.expenses

/** What the list offers around today; an address with another month still shows it. */
const MONTHS_BACK = 24
const MONTHS_AHEAD = 24

const nameOf = (row: ExpenseRow) => row.description ?? row.categoryName

function Failed({ traceId, onRetry }: { traceId: string | undefined; onRetry: () => void }) {
  return (
    <div role="alert" className="panel panel-center panel-error">
      <h2 className="panel-title-sm">{t.errorTitle}</h2>
      <p className="panel-body">{t.errorBody}</p>
      {traceId && (
        <p className="panel-body">
          {t.supportCode} <code className="trace-id">{traceId}</code>
        </p>
      )}
      <button type="button" className="button-primary" onClick={onRetry}>
        {t.retry}
      </button>
    </div>
  )
}

function ExpenseTable({
  data,
  onDelete,
}: {
  data: ExpenseList
  onDelete: (row: ExpenseRow, opener: HTMLButtonElement) => void
}) {
  return (
    <div className="table-box">
      <table className="quote-table expense-table">
        <caption>{t.caption(formatPeriod(data.month))}</caption>
        <thead>
          <tr>
            <th scope="col">{t.colDate}</th>
            <th scope="col">{t.colCategory}</th>
            <th scope="col">{t.colDescription}</th>
            <th scope="col">{t.colRecurrence}</th>
            <th scope="col" className="num">
              {t.colAmount}
            </th>
            <th scope="col">{t.colActions}</th>
          </tr>
        </thead>
        <tbody>
          {data.items.map((row) => (
            <tr key={row.id}>
              <td>{formatDate(row.occursOn)}</td>
              <td>{row.categoryName}</td>
              <td className="wrap">{row.description ?? '—'}</td>
              <td>
                {row.recurrence === 'Monthly' ? (
                  <>
                    <span className="status status-monthly">{t.monthly}</span>
                    {row.lastMonth && (
                      <div className="row-sub">{t.until(formatPeriod(row.lastMonth))}</div>
                    )}
                  </>
                ) : (
                  t.once
                )}
              </td>
              <td className="num strong">{formatMoney(row.amount)}</td>
              <td>
                <div className="actions">
                  <Link
                    to={`/giderler/${row.id}/duzenle?ay=${data.month}`}
                    className="button-secondary button-tall"
                    aria-label={t.editLabel(nameOf(row))}
                  >
                    {t.edit}
                  </Link>
                  <button
                    type="button"
                    className="button-secondary button-tall"
                    aria-label={t.deleteLabel(nameOf(row))}
                    onClick={(e) => onDelete(row, e.currentTarget)}
                  >
                    {t.delete}
                  </button>
                </div>
              </td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <th scope="row" colSpan={4}>
              {t.total}
            </th>
            <td className="num">{formatMoney(data.listTotal)}</td>
            <td />
          </tr>
        </tfoot>
      </table>
    </div>
  )
}

/** S-1, S-2, S-6 (spec 0008): a month's expenses. */
export function ExpensesPage() {
  const queryClient = useQueryClient()
  const [params, setParams] = useSearchParams()
  const now = currentPeriod()
  const asked = params.get('ay') ?? ''
  const month = /^20\d{2}-(0[1-9]|1[0-2])$/.test(asked) ? asked : now
  const [categoryId, setCategoryId] = useState('')
  const [deleting, setDeleting] = useState<ExpenseRow | null>(null)
  const [notice, setNotice] = useState('')
  const opener = useRef<HTMLButtonElement>(null)
  const newExpense = useRef<HTMLAnchorElement>(null)
  const categories = useQuery({ queryKey: expenseKeys.categories, queryFn: getCategories })
  const query = useQuery({
    queryKey: expenseKeys.list(month, categoryId),
    queryFn: () => getExpenses(month, categoryId),
    staleTime: 0,
    gcTime: 0,
    placeholderData: (previous) => previous,
  })
  // Another category keeps the old rows until its own arrive; another month must not (its name,
  // total and dates would describe the wrong one).
  const shown = shownData(query)
  const data = shown?.month === month ? shown : undefined
  // The row went with its list; the question about it must not come back with the next one (B-40).
  if (deleting && !data) setDeleting(null)

  let body
  if (!data && !query.isError) {
    body = (
      <p role="status" className="small muted">
        {t.loading}
      </p>
    )
    // A failed re-read keeps the list it had; a 403 is an answer and takes it away.
  } else if (!data) {
    body =
      query.error instanceof SessionExpiredError ? null : (
        <Failed
          traceId={query.error instanceof ApiError ? query.error.traceId : undefined}
          onRetry={() => void query.refetch()}
        />
      )
  } else if (data.items.length === 0) {
    body = (
      <div className="panel panel-center">
        <h2 className="panel-title-sm">{categoryId ? t.emptyFilterTitle : t.emptyTitle}</h2>
        <p className="panel-body">
          {categoryId ? t.emptyFilterBody : t.emptyBody(formatPeriod(data.month))}
        </p>
      </div>
    )
  } else {
    body = (
      <ExpenseTable
        data={data}
        onDelete={(row, button) => {
          opener.current = button
          setNotice('')
          setDeleting(row)
        }}
      />
    )
  }

  return (
    <AppShell title={strings.sections.giderler}>
      <div className="page-head">
        <h1 className="page-title">
          {data
            ? t.headSummary(formatPeriod(data.month), formatMoney(data.monthTotal))
            : strings.sections.giderler}
        </h1>
        <p className="small muted">{t.headNote}</p>
      </div>
      <div className="toolbar">
        <div className="filters">
          <MonthSelect
            id="filter-month"
            label={t.filterMonth}
            value={month}
            from={addMonths(now, -MONTHS_BACK)}
            to={addMonths(now, MONTHS_AHEAD)}
            onChange={(value) => {
              setNotice('')
              setParams({ ay: value })
            }}
          />
          <div className="field">
            <label htmlFor="filter-category">{t.filterCategory}</label>
            <select
              id="filter-category"
              value={categoryId}
              onChange={(e) => {
                setNotice('')
                setCategoryId(e.target.value)
              }}
            >
              <option value="">{t.allCategories}</option>
              {(categories.data ?? []).map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </select>
          </div>
        </div>
        <Link ref={newExpense} to={`/giderler/yeni?ay=${month}`} className="button-primary">
          {t.newExpense}
        </Link>
      </div>
      <p role="status" className="notice small muted">
        {notice}
      </p>
      <StaleNotice query={query} what="list" />
      {body}
      {data && deleting && (
        <ConfirmDialog
          title={t.deleteTitle}
          body={t.deleteBody(
            [nameOf(deleting), deleting.categoryName, formatDate(deleting.occursOn)].join(' · '),
            formatMoney(deleting.amount),
            deleting.recurrence === 'Monthly',
          )}
          submitLabel={t.deleteTitle}
          dismissLabel={t.dismiss}
          failed={t.deleteFailed}
          missing={t.gone}
          danger
          onConfirm={async () => {
            await deleteExpense(deleting.id, deleting.version)
          }}
          onDone={() => {
            setDeleting(null)
            setNotice(t.deleted(nameOf(deleting)))
            // The row's own button is about to go.
            newExpense.current?.focus()
            void queryClient.invalidateQueries({ queryKey: expenseKeys.all })
            void queryClient.invalidateQueries({ queryKey: ['scorecard'] })
          }}
          onClose={() => {
            setDeleting(null)
            opener.current?.focus()
          }}
        />
      )}
    </AppShell>
  )
}
