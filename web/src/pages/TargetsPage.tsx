import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { ApiError, SessionExpiredError } from '../api/client'
import { getTargets, saveTargets, targetKeys } from '../api/targets'
import type { Money, TargetHistoryItem, TargetYear } from '../api/types'
import { AppShell } from '../components/AppShell'
import { formatInstant, formatMoney, moneyToInput } from '../lib/format'
import {
  monthTitle,
  parseTarget,
  previewFigures,
  savedFigures,
  type YearFigures,
} from '../lib/targets'
import { strings } from '../strings.tr'

const t = strings.targets

type Group = 'months' | 'quarters'

/**
 * What the user has typed for one year. `version` is taken together with the values on the first
 * edit: a background refetch may bring a newer version, and sending that with older values would
 * silently overwrite someone else's change (R-6, Known trap).
 */
interface Draft {
  version: number | null
  months: string[]
  quarters: string[]
}

const typed = (amount: Money | null) => (amount === null ? '' : moneyToInput(amount))

const toDraft = (data: TargetYear): Draft => ({
  version: data.version,
  months: data.months.map((m) => typed(m.amount)),
  quarters: data.quarters.map((q) => typed(q.manual)),
})

/** Field name as the API names it ("months[1]") → message. */
type Errors = Record<string, string>

function check(draft: Draft): Errors {
  const errors: Errors = {}
  for (const group of ['months', 'quarters'] as const) {
    draft[group].forEach((input, i) => {
      const result = parseTarget(input)
      if (!result.ok) errors[`${group}[${i}]`] = t.problems[result.reason]
    })
  }
  return errors
}

const digits = (input: string) => {
  const result = parseTarget(input)
  return result.ok ? result.digits : null
}

/** "₺20.000" and which way the hand-typed quarter is off. */
function offBy(difference: Money) {
  const less = difference.startsWith('-')
  return { less, amount: formatMoney(less ? difference.slice(1) : difference) }
}

function Warnings({ figures }: { figures: YearFigures }) {
  const off = figures.quarters.flatMap((q, i) =>
    q.difference === null ? [] : [{ quarter: i + 1, total: q.total, ...offBy(q.difference) }],
  )
  if (off.length === 0) return null
  return (
    <div className="alert alert-warning">
      {off.map((q) => (
        <div key={q.quarter}>
          {q.less ? t.warningLess(q.quarter, q.amount) : t.warningMore(q.quarter, q.amount)}{' '}
          {q.total === null ? t.warningNoMonths : t.warningUse(formatMoney(q.total))}
        </div>
      ))}
    </div>
  )
}

function TargetTable({
  data,
  draft,
  figures,
  errors,
  readOnly,
  onType,
}: {
  data: TargetYear
  draft: Draft
  figures: YearFigures
  errors: Errors
  readOnly: boolean
  onType: (group: Group, index: number, value: string) => void
}) {
  // A fiscal year that does not start in January spans two calendar years: name the year too.
  const spansYears = !data.months[0]?.period.endsWith('-01')
  const field = (group: Group, index: number, label: string, warning?: string) => {
    const id = `target-${group}-${index}`
    const error = errors[`${group}[${index}]`]
    const note = error ?? warning
    return (
      <div className="field">
        <label htmlFor={id}>{label}</label>
        <input
          id={id}
          inputMode="numeric"
          autoComplete="off"
          value={draft[group][index] ?? ''}
          readOnly={readOnly}
          onChange={(e) => onType(group, index, e.target.value)}
          aria-invalid={error ? true : undefined}
          aria-describedby={note ? `${id}-note` : undefined}
        />
        {note && (
          <span id={`${id}-note`} className={error ? 'field-error' : 'row-flag'}>
            {note}
          </span>
        )}
      </div>
    )
  }

  return (
    <div className="table-box">
      <table className="quote-table target-table">
        <caption>{t.caption(data.year)}</caption>
        <colgroup>
          <col className="target-quarter" />
          <col span={3} />
          <col className="target-total-col" />
          <col className="target-manual" />
        </colgroup>
        <thead>
          <tr>
            <th scope="col">{t.colQuarter}</th>
            {[1, 2, 3].map((n) => (
              <th key={n} scope="col" className="num">
                {t.colMonth(n)}
              </th>
            ))}
            <th scope="col" className="num">
              {t.colTotal}
            </th>
            <th scope="col" className="num">
              {t.colManual}
            </th>
          </tr>
        </thead>
        <tbody>
          {figures.quarters.map((figure, q) => {
            const off = figure.difference === null ? null : offBy(figure.difference)
            return (
              <tr key={q}>
                <th scope="row">{t.quarter(q + 1)}</th>
                {data.months.slice(q * 3, q * 3 + 3).map((m, i) => (
                  <td key={m.period} className="num">
                    {field(
                      'months',
                      q * 3 + i,
                      spansYears
                        ? `${monthTitle(m.period)} ${m.period.slice(0, 4)}`
                        : monthTitle(m.period),
                    )}
                  </td>
                ))}
                <td className="num target-total">
                  {figure.total === null ? '—' : formatMoney(figure.total)}
                </td>
                <td className="num">
                  {field(
                    'quarters',
                    q,
                    t.quarterField(q + 1),
                    off ? (off.less ? t.less(off.amount) : t.more(off.amount)) : undefined,
                  )}
                </td>
              </tr>
            )
          })}
        </tbody>
        <tfoot>
          <tr>
            <th scope="row" colSpan={4}>
              {t.yearTotal}
            </th>
            <td className="num">{figures.total === null ? '—' : formatMoney(figures.total)}</td>
            <td />
          </tr>
        </tfoot>
      </table>
    </div>
  )
}

function History({ year, items }: { year: number; items: TargetHistoryItem[] }) {
  if (items.length === 0) return null
  const amount = (value: Money | null) => (value === null ? t.noTarget : formatMoney(value))
  return (
    <>
      <div className="table-box">
        <table className="quote-table target-history">
          <caption>{t.historyCaption}</caption>
          <thead>
            <tr>
              <th scope="col">{t.historyWhen}</th>
              <th scope="col">{t.historyWho}</th>
              <th scope="col">{t.historyPeriod}</th>
              <th scope="col" className="num">
                {t.historyBefore}
              </th>
              <th scope="col" className="num">
                {t.historyAfter}
              </th>
            </tr>
          </thead>
          <tbody>
            {items.map((h) => (
              <tr key={`${h.at}-${h.period ?? h.quarter}`}>
                <th scope="row">{formatInstant(h.at)}</th>
                <td>{h.by ?? '—'}</td>
                <td>
                  {h.period === null
                    ? t.historyQuarter(h.quarter ?? 0, year)
                    : `${monthTitle(h.period)} ${h.period.slice(0, 4)}`}
                </td>
                <td className="num">{amount(h.before)}</td>
                <td className="num strong">{amount(h.after)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="chain-foot">{t.historyNote(items.length)}</p>
    </>
  )
}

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

/** S-1…S-5, S-7 (spec 0007): the Owner's targets, one fiscal year at a time. */
export function TargetsPage() {
  const queryClient = useQueryClient()
  const [year, setYear] = useState<number | null>(null)
  // Kept per year: looking at another year does not lose what was typed.
  const [drafts, setDrafts] = useState<Record<number, Draft>>({})
  const [errors, setErrors] = useState<Errors>({})
  const [failure, setFailure] = useState<string | null>(null)
  const [saved, setSaved] = useState(false)
  const [busy, setBusy] = useState(false)
  const query = useQuery({
    queryKey: targetKeys.year(year),
    queryFn: () => getTargets(year),
    gcTime: 0,
    placeholderData: (previous) => previous,
  })

  const clearMessages = () => {
    setFailure(null)
    setSaved(false)
  }

  const onType = (data: TargetYear, group: Group, index: number, value: string) => {
    const draft = drafts[data.year] ?? toDraft(data)
    const values = draft[group].map((v, i) => (i === index ? value : v))
    setDrafts({ ...drafts, [data.year]: { ...draft, [group]: values } })
    setErrors(
      Object.fromEntries(Object.entries(errors).filter(([name]) => name !== `${group}[${index}]`)),
    )
    clearMessages()
  }

  const submit = async (event: FormEvent, data: TargetYear) => {
    event.preventDefault()
    if (busy || query.isPlaceholderData) return
    const draft = drafts[data.year] ?? toDraft(data)
    const found = check(draft)
    setErrors(found)
    clearMessages()
    if (Object.keys(found).length > 0) return
    setBusy(true)
    try {
      const stored = await saveTargets({
        year: data.year,
        version: draft.version,
        months: draft.months.map(digits),
        quarters: draft.quarters.map(digits),
      })
      // A read that started before this save would otherwise put the old values back.
      await queryClient.cancelQueries({ queryKey: targetKeys.year(stored.year) })
      queryClient.setQueryData(targetKeys.year(stored.year), stored)
      setYear(stored.year)
      setDrafts((all) =>
        Object.fromEntries(Object.entries(all).filter(([y]) => Number(y) !== stored.year)),
      )
      setSaved(true)
      await queryClient.invalidateQueries({ queryKey: ['scorecard'] })
    } catch (error) {
      if (error instanceof ApiError && error.code === 'targets_changed') {
        setFailure(t.changed)
      } else {
        const fields = error instanceof ApiError && error.status === 400 ? error.fields : {}
        const known = Object.entries(fields).filter(([name]) => /^(months|quarters)\[/.test(name))
        setErrors(Object.fromEntries(known.map(([name, messages]) => [name, messages[0] ?? ''])))
        if (known.length === 0) setFailure(t.failed)
      }
    } finally {
      setBusy(false)
    }
  }

  let body
  if (query.isPending || (query.isError && query.isFetching)) {
    body = (
      <p role="status" className="small muted">
        {t.loading}
      </p>
    )
  } else if (query.isError) {
    body =
      query.error instanceof SessionExpiredError ? null : (
        <Failed
          traceId={query.error instanceof ApiError ? query.error.traceId : undefined}
          onRetry={() => void query.refetch()}
        />
      )
  } else {
    const data = query.data
    const loadingYear = query.isPlaceholderData
    const draft = drafts[data.year]
    const shown = draft ?? toDraft(data)
    const figures = draft ? previewFigures(draft.months, draft.quarters) : savedFigures(data)
    const nothingSaved =
      data.months.every((m) => m.amount === null) && data.quarters.every((q) => q.manual === null)
    const errorCount = Object.keys(errors).length
    const message = failure ?? (errorCount > 0 ? t.invalid(errorCount) : null)
    body = (
      <form className="target-form" noValidate onSubmit={(e) => void submit(e, data)}>
        <div className="toolbar">
          <div className="field target-year">
            <label htmlFor="target-year">{t.year}</label>
            <select
              id="target-year"
              value={year ?? data.year}
              disabled={busy}
              onChange={(e) => {
                setYear(Number(e.target.value))
                setErrors({})
                clearMessages()
              }}
            >
              {data.years.map((y) => (
                <option key={y} value={y}>
                  {y}
                </option>
              ))}
            </select>
          </div>
          {/* Not disabled: that would drop the keyboard focus while saving; submit() refuses instead. */}
          <button
            type="submit"
            className="button-primary"
            aria-disabled={busy || loadingYear ? true : undefined}
          >
            {busy ? t.saving : t.save}
          </button>
        </div>
        {message && (
          <div role="alert" className="alert alert-error">
            {message}
          </div>
        )}
        {saved && (
          <div role="status" className="alert alert-ok">
            {t.saved}
          </div>
        )}
        {loadingYear ? (
          <p role="status" className="small muted">
            {t.loading}
          </p>
        ) : (
          <>
            {nothingSaved && !draft && <div className="alert alert-info">{t.empty(data.year)}</div>}
            <Warnings figures={figures} />
            <TargetTable
              data={data}
              draft={shown}
              figures={figures}
              errors={errors}
              readOnly={busy}
              onType={(group, index, value) => onType(data, group, index, value)}
            />
            <History year={data.year} items={data.history} />
          </>
        )}
      </form>
    )
  }

  return (
    <AppShell title={t.title}>
      <div className="page-head">
        <h1 className="page-title">{t.title}</h1>
        <p className="small muted">{t.note}</p>
      </div>
      {body}
    </AppShell>
  )
}
