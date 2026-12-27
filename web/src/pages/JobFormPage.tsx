import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiError } from '../api/client'
import { createJob, getOpenableQuotes, jobKeys } from '../api/jobs'
import { getCustomers, quoteKeys } from '../api/quotes'
import type { OpenableQuote } from '../api/types'
import { AllocationFields } from '../components/AllocationFields'
import { AppShell } from '../components/AppShell'
import {
  allocationErrors,
  checkAllocation,
  defaultAllocation,
  toPlanInput,
  type AllocationErrors,
} from '../lib/allocation'
import { formatMoney } from '../lib/format'
import { parseKurus } from '../lib/money'
import { strings } from '../strings.tr'

const t = strings.jobForm

const ownFields = ['quoteId', 'customerId', 'title', 'amount'] as const
type OwnField = (typeof ownFields)[number]
type Values = Record<OwnField, string>
type Errors = Partial<Record<OwnField, string>> & AllocationErrors
type Source = 'quote' | 'direct'

function check(source: Source, values: Values): Errors {
  if (source === 'quote') return values.quoteId ? {} : { quoteId: t.quoteRequired }
  const errors: Errors = {}
  if (!values.customerId) errors.customerId = t.customerRequired
  const title = values.title.trim()
  if (!title) errors.title = t.titleRequired
  else if (title.length > 200) errors.title = t.titleTooLong
  const amount = parseKurus(values.amount)
  if (!amount.ok) errors.amount = t.amountErrors[amount.reason]
  return errors
}

/** The errors without the allocation's: those belong to the choice that was just changed. */
function ownErrors(errors: Errors): Errors {
  const kept: Errors = {}
  for (const field of ownFields) if (errors[field]) kept[field] = errors[field]
  return kept
}

function serverErrors(error: ApiError): Errors {
  const errors: Errors = allocationErrors(error.fields)
  for (const field of ownFields) {
    const message = error.fields[field]?.[0]
    if (message) errors[field] = message
  }
  return errors
}

function JobForm({ quotes, quotesFailed }: { quotes: OpenableQuote[]; quotesFailed: boolean }) {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const customers = useQuery({ queryKey: quoteKeys.customers, queryFn: getCustomers })
  const customersFailed = customers.isError && !customers.data
  const [source, setSource] = useState<Source>(quotes.length > 0 ? 'quote' : 'direct')
  const [values, setValues] = useState<Values>({
    quoteId: '',
    customerId: '',
    title: '',
    amount: '',
  })
  const [allocation, setAllocation] = useState(defaultAllocation)
  const [errors, setErrors] = useState<Errors>({})
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const errorCount = Object.keys(errors).length

  const set = (field: OwnField, value: string) => setValues({ ...values, [field]: value })

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    const found = { ...check(source, values), ...checkAllocation(allocation) }
    setErrors(found)
    setFailure(null)
    if (Object.keys(found).length > 0) return
    const amount = parseKurus(values.amount)
    const plan = toPlanInput(allocation)
    setBusy(true)
    try {
      const saved = await createJob(
        source === 'quote'
          ? { quoteId: values.quoteId, plan }
          : {
              customerId: values.customerId,
              title: values.title.trim(),
              amount: amount.ok ? amount.wire : values.amount,
              plan,
            },
      )
      // The quote's own page now names its job.
      void queryClient.invalidateQueries({ queryKey: quoteKeys.all })
      await queryClient.invalidateQueries({ queryKey: jobKeys.all })
      navigate(`/isler?is=${saved.id}`)
    } catch (error) {
      const refused = error instanceof ApiError ? serverErrors(error) : {}
      if (Object.keys(refused).length > 0) setErrors(refused)
      else
        setFailure(
          error instanceof ApiError && error.status === 409 ? (error.detail ?? t.failed) : t.failed,
        )
    } finally {
      setBusy(false)
    }
  }

  const invalid = (field: OwnField) => ({
    'aria-invalid': errors[field] ? true : undefined,
    'aria-describedby': errors[field] ? `${field}-error` : undefined,
  })
  const error = (field: OwnField) =>
    errors[field] && (
      <span id={`${field}-error`} className="field-error">
        {errors[field]}
      </span>
    )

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
      <fieldset className="choice">
        <legend>{t.source}</legend>
        <label className="choice-item">
          <input
            type="radio"
            name="source"
            checked={source === 'quote'}
            disabled={quotes.length === 0}
            aria-describedby={quotes.length === 0 ? 'no-quotes' : undefined}
            onChange={() => {
              setSource('quote')
              setErrors({})
            }}
          />
          {t.fromQuote}
        </label>
        {quotes.length === 0 && (
          <span id="no-quotes" className="field-hint">
            {quotesFailed ? t.quotesFailed : t.noQuotes}
          </span>
        )}
        <label className="choice-item">
          <input
            type="radio"
            name="source"
            checked={source === 'direct'}
            onChange={() => {
              setSource('direct')
              setErrors({})
            }}
          />
          {t.direct}
        </label>
      </fieldset>
      {source === 'quote' ? (
        <div className="field">
          <label htmlFor="quoteId">{t.quote}</label>
          <select
            id="quoteId"
            value={values.quoteId}
            onChange={(e) => set('quoteId', e.target.value)}
            {...invalid('quoteId')}
          >
            <option value="">{t.quotePlaceholder}</option>
            {quotes.map((q) => (
              <option key={q.id} value={q.id}>
                {t.quoteOption(q.number, q.title, q.customerTitle, formatMoney(q.amount))}
              </option>
            ))}
          </select>
          {error('quoteId')}
        </div>
      ) : (
        <>
          <div className="form-row form-row-top">
            <div className="field grow">
              <label htmlFor="customerId">{t.customer}</label>
              <select
                id="customerId"
                value={values.customerId}
                onChange={(e) => set('customerId', e.target.value)}
                {...invalid('customerId')}
                aria-describedby={
                  [errors.customerId && 'customerId-error', customersFailed && 'customers-failed']
                    .filter(Boolean)
                    .join(' ') || undefined
                }
              >
                <option value="">{t.customerPlaceholder}</option>
                {(customers.data ?? []).map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.title}
                  </option>
                ))}
              </select>
              {error('customerId')}
              {customersFailed && (
                <span id="customers-failed" className="field-hint">
                  {t.customersFailed}
                </span>
              )}
            </div>
            <div className="field grow">
              <label htmlFor="title">{t.jobTitle}</label>
              <input
                id="title"
                value={values.title}
                onChange={(e) => set('title', e.target.value)}
                {...invalid('title')}
              />
              {error('title')}
            </div>
          </div>
          <div className="field field-half">
            <label htmlFor="amount">
              {allocation.kind === 'OpenEnded' ? t.monthlyAmount : t.amount}
            </label>
            <input
              id="amount"
              inputMode="decimal"
              value={values.amount}
              onChange={(e) => set('amount', e.target.value)}
              {...invalid('amount')}
            />
            {error('amount')}
          </div>
        </>
      )}
      <AllocationFields
        variant="radios"
        idPrefix="plan"
        values={allocation}
        errors={errors}
        onChange={(next) => {
          setAllocation(next)
          setErrors(ownErrors(errors))
        }}
      />
      <p className="chain-foot">{strings.allocation.rounding}</p>
      <div className="actions">
        <button type="submit" className="button-primary" aria-disabled={busy ? true : undefined}>
          {busy ? t.saving : t.save}
        </button>
        <Link to="/isler" className="button-secondary button-tall">
          {t.cancel}
        </Link>
      </div>
    </form>
  )
}

/** S-3 (spec 0005, R-3): a job from a won quote without one, or without a quote. */
export function JobFormPage() {
  const quotes = useQuery({
    queryKey: jobKeys.openableQuotes,
    queryFn: getOpenableQuotes,
    staleTime: 0,
    gcTime: 0,
  })
  return (
    <AppShell title={strings.sections.isler}>
      <div className="page-head">
        <h1 className="page-title">{t.title}</h1>
        <p className="small muted">{t.note}</p>
      </div>
      {quotes.isPending ? (
        <p role="status" className="small muted">
          {strings.jobs.loading}
        </p>
      ) : (
        <JobForm quotes={quotes.data ?? []} quotesFailed={quotes.isError} />
      )}
    </AppShell>
  )
}
