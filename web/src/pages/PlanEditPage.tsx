import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { ApiError } from '../api/client'
import { getJob, jobKeys, savePlan } from '../api/jobs'
import { shownData } from '../api/shownData'
import type { JobDetail } from '../api/types'
import { AppShell } from '../components/AppShell'
import { loadFailedText } from '../components/LoadFailed'
import { MonthSelect } from '../components/MonthSelect'
import { MAX_MONTHS, contractLabel } from '../lib/allocation'
import { amountToInput, formatExact, fromKurus, parseKurus, toKurus } from '../lib/money'
import { addMonths, currentPeriod, formatPeriod } from '../lib/period'
import { strings } from '../strings.tr'

const t = strings.planEdit

interface Row {
  key: string
  id: string | null
  period: string
  amount: string
}

type RowErrors = Record<string, { period?: string; amount?: string }>

/** "₺333,34 eksik" or "₺333,34 fazla"; null when the lines give exactly the contract amount. */
function differenceText(total: bigint, contract: bigint): string | null {
  if (total === contract) return null
  return total < contract
    ? t.missing(formatExact(fromKurus(contract - total)))
    : t.extra(formatExact(fromKurus(total - contract)))
}

function PlanForm({ job: opened }: { job: JobDetail }) {
  // The rows are a copy, so the version saved with them comes from the same copy. The page's query
  // may read the job again (after a reconnect); a newer version there must end in a 409, not in
  // these rows replacing someone else's change (R-9).
  const [job] = useState(opened)
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const added = useRef(0)
  const addButton = useRef<HTMLButtonElement>(null)
  const [focusRow, setFocusRow] = useState<string | null>(null)
  const [rows, setRows] = useState<Row[]>(() =>
    job.lines
      .filter((line) => line.status === 'Waiting')
      .map((line) => ({
        key: line.id,
        id: line.id,
        period: line.period,
        amount: amountToInput(line.amount),
      })),
  )
  const [errors, setErrors] = useState<RowErrors>({})
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    if (focusRow) document.getElementById(`${focusRow}-period`)?.focus()
  }, [focusRow])

  const openEnded = job.allocation === 'OpenEnded'
  const now = currentPeriod()
  const last = job.lines.at(-1)?.period ?? now
  const from = [job.firstMonth, addMonths(now, -24)].sort()[0] ?? now
  const to =
    openEnded && job.plannedThrough
      ? job.plannedThrough
      : addMonths(last > now ? last : now, MAX_MONTHS)

  const collected = job.lines
    .filter((line) => line.status === 'Collected')
    .reduce((sum, line) => sum + toKurus(line.amount), 0n)
  const total = rows.reduce((sum, row) => {
    const amount = parseKurus(row.amount)
    return amount.ok ? sum + amount.kurus : sum
  }, collected)
  const difference = openEnded ? null : differenceText(total, toKurus(job.contractAmount))
  const errorCount = Object.values(errors).reduce((n, e) => n + Object.keys(e).length, 0)

  const change = (key: string, values: Partial<Row>) =>
    setRows(rows.map((row) => (row.key === key ? { ...row, ...values } : row)))

  const add = () => {
    const key = `new-${++added.current}`
    const latest = rows.reduce((max, row) => (row.period > max ? row.period : max), '')
    const next = latest ? addMonths(latest, 1) : now
    setRows([...rows, { key, id: null, period: next > to ? to : next, amount: '' }])
    setFocusRow(key)
  }

  const remove = (key: string) => {
    setRows(rows.filter((row) => row.key !== key))
    setErrors(Object.fromEntries(Object.entries(errors).filter(([row]) => row !== key)))
    addButton.current?.focus()
  }

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    const found: RowErrors = {}
    const lines = rows.map((row) => {
      const amount = parseKurus(row.amount)
      if (!amount.ok) found[row.key] = { amount: strings.jobForm.amountErrors[amount.reason] }
      return { id: row.id, period: row.period, amount: amount.ok ? amount.wire : row.amount }
    })
    setErrors(found)
    setFailure(null)
    if (Object.keys(found).length > 0) return
    if (difference) {
      setFailure(t.mismatch(difference))
      return
    }
    setBusy(true)
    try {
      const saved = await savePlan(job.id, job.version, lines)
      queryClient.setQueryData(jobKeys.detail(job.id), saved)
      await queryClient.invalidateQueries({ queryKey: jobKeys.all })
      navigate(`/isler?is=${job.id}`)
    } catch (error) {
      const refused = error instanceof ApiError ? error : null
      const rejected: RowErrors = {}
      rows.forEach((row, i) => {
        const period = refused?.fields[`lines[${i}].period`]?.[0]
        const amount = refused?.fields[`lines[${i}].amount`]?.[0]
        if (period || amount)
          rejected[row.key] = { ...(period ? { period } : {}), ...(amount ? { amount } : {}) }
      })
      setErrors(rejected)
      if (Object.keys(rejected).length === 0)
        setFailure(
          refused?.fields.lines?.[0] ??
            (refused?.status === 409 ? (refused.detail ?? strings.jobs.changed) : t.failed),
        )
      setBusy(false)
    }
  }

  return (
    <form className="panel form-panel form-wide" noValidate onSubmit={(e) => void submit(e)}>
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
      {rows.map((row, i) => (
        <div key={row.key} role="group" aria-label={t.row(i + 1)} className="form-row form-row-top">
          <MonthSelect
            id={`${row.key}-period`}
            label={t.month}
            value={row.period}
            from={from}
            to={to}
            error={errors[row.key]?.period}
            onChange={(period) => change(row.key, { period })}
          />
          <div className="field grow">
            <label htmlFor={`${row.key}-amount`}>{t.amount}</label>
            <input
              id={`${row.key}-amount`}
              inputMode="decimal"
              className="num"
              value={row.amount}
              onChange={(e) => change(row.key, { amount: e.target.value })}
              aria-invalid={errors[row.key]?.amount ? true : undefined}
              aria-describedby={errors[row.key]?.amount ? `${row.key}-amount-error` : undefined}
            />
            {errors[row.key]?.amount && (
              <span id={`${row.key}-amount-error`} className="field-error">
                {errors[row.key]?.amount}
              </span>
            )}
          </div>
          <button
            type="button"
            className="button-secondary button-tall row-remove"
            aria-label={t.removeLabel(formatPeriod(row.period), i + 1)}
            onClick={() => remove(row.key)}
          >
            {t.remove}
          </button>
        </div>
      ))}
      <div className="actions">
        <button
          ref={addButton}
          type="button"
          className="button-secondary button-tall"
          onClick={add}
        >
          {t.add}
        </button>
      </div>
      <dl className="kv">
        {!openEnded && (
          <div className="kv-row">
            <dt>{t.contract}</dt>
            <dd>{formatExact(job.contractAmount)}</dd>
          </div>
        )}
        {collected > 0n && (
          <div className="kv-row">
            <dt>{t.collected}</dt>
            <dd>{formatExact(fromKurus(collected))}</dd>
          </div>
        )}
        <div className="kv-row">
          <dt>{t.total}</dt>
          <dd>{formatExact(fromKurus(total))}</dd>
        </div>
        {!openEnded && (
          <div className="kv-row kv-total">
            <dt>{t.difference}</dt>
            <dd className={difference ? 'kv-wrong' : undefined}>{difference ?? t.noDifference}</dd>
          </div>
        )}
      </dl>
      {openEnded && <p className="chain-foot">{t.openEndedNote}</p>}
      <div className="actions">
        <button type="submit" className="button-primary" aria-disabled={busy ? true : undefined}>
          {busy ? t.saving : t.save}
        </button>
        <Link to={`/isler?is=${job.id}`} className="button-secondary button-tall">
          {t.cancel}
        </Link>
      </div>
    </form>
  )
}

/** S-5 (spec 0005, R-6): the waiting lines of an active job, as one complete list. */
export function PlanEditPage() {
  const { id = '' } = useParams()
  const query = useQuery({ queryKey: jobKeys.detail(id), queryFn: () => getJob(id), staleTime: 0 })
  // PlanForm copies the job once, when it opens, so it waits for one read that succeeded since the page
  // was opened; isFetchedAfterMount alone is also true after a failed one.
  const [readId, setReadId] = useState<string | null>(null)
  if (readId !== id && query.isSuccess && query.isFetchedAfterMount) setReadId(id)
  const job = readId === id ? shownData(query) : undefined

  let body
  if (query.isPending || !query.isFetchedAfterMount)
    body = (
      <p role="status" className="small muted">
        {strings.jobs.planLoading}
      </p>
    )
  // After that a failed refetch keeps the form with what was typed; saving an old copy ends in a 409.
  else if (job?.status !== 'Active')
    body = (
      <>
        <div role="alert" className="alert alert-error">
          {job
            ? t.closed
            : query.error instanceof ApiError && query.error.status === 404
              ? strings.jobs.notFound
              : loadFailedText(strings.jobs.planFailed, query.error)}
        </div>
        <div className="actions">
          <Link to={`/isler?is=${id}`} className="button-secondary button-tall">
            {t.backToJob}
          </Link>
        </div>
      </>
    )
  else body = <PlanForm key={job.id} job={job} />

  return (
    <AppShell title={strings.sections.isler}>
      <div className="page-head">
        <h1 className="page-title">{job ? t.title(job.number) : t.loadingTitle}</h1>
        {job && (
          <p className="small muted">{t.meta(job.title, job.customerTitle, contractLabel(job))}</p>
        )}
      </div>
      {body}
    </AppShell>
  )
}
