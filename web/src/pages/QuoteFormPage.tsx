import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { ApiError } from '../api/client'
import { createQuote, getCustomers, getQuote, quoteKeys, updateDraft } from '../api/quotes'
import type { QuoteDetail } from '../api/types'
import { useFormSource } from '../api/useFormSource'
import { AppShell } from '../components/AppShell'
import { quoteFailedText } from '../components/LoadFailed'
import { moneyToInput, parseWholeLira } from '../lib/format'
import { strings } from '../strings.tr'
import { CustomerForm } from './CustomersPage'

const t = strings.quoteForm

type Field = 'customerId' | 'title' | 'amount' | 'validUntil' | 'scopeNote'
type Values = Record<Field, string>
type Errors = Partial<Record<Field, string>>

const amountMessages = {
  required: t.amountRequired,
  notNumber: t.amountNotNumber,
  cents: t.amountCents,
  notPositive: t.amountPositive,
} as const

function check(values: Values): Errors {
  const errors: Errors = {}
  if (!values.customerId) errors.customerId = t.customerRequired
  const title = values.title.trim()
  if (!title) errors.title = t.titleRequired
  else if (title.length > 200) errors.title = t.titleTooLong
  const amount = parseWholeLira(values.amount)
  if (!amount.ok) errors.amount = amountMessages[amount.reason]
  if (!values.validUntil) errors.validUntil = t.validUntilRequired
  if (values.scopeNote.length > 2000) errors.scopeNote = t.noteTooLong
  return errors
}

const fieldOrder: Field[] = ['customerId', 'title', 'amount', 'validUntil', 'scopeNote']

/** The fields' errors from the server's 400 (it judges "not before today" in the organization's time zone). */
export function serverFieldErrors(error: ApiError): Errors {
  const errors: Errors = {}
  for (const [key, messages] of Object.entries(error.fields)) {
    const field = (key.charAt(0).toLowerCase() + key.slice(1)) as Field
    if (fieldOrder.includes(field) && messages[0]) errors[field] = messages[0]
  }
  return errors
}

function QuoteForm({ quote: opened }: { quote?: QuoteDetail }) {
  // The fields are a copy, so the version saved with them comes from the same copy: a newer one read
  // meanwhile must end in a 409, not in these fields replacing someone else's change (B-28).
  const [quote] = useState(opened)
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const customers = useQuery({ queryKey: quoteKeys.customers, queryFn: getCustomers })
  // An empty list alone would read as "no customers".
  const customersFailed = customers.isError && !customers.data
  const r0 = quote?.revisions[0]
  const [values, setValues] = useState<Values>({
    customerId: quote?.customerId ?? '',
    title: quote?.title ?? '',
    amount: r0 ? moneyToInput(r0.amount) : '',
    validUntil: r0?.validUntil ?? '',
    scopeNote: r0?.scopeNote ?? '',
  })
  const [errors, setErrors] = useState<Errors>({})
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [addingCustomer, setAddingCustomer] = useState(false)
  const errorCount = Object.keys(errors).length

  const set = (field: Field, value: string) => setValues({ ...values, [field]: value })

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    const found = check(values)
    setErrors(found)
    setFailure(null)
    if (Object.keys(found).length > 0) return
    const amount = parseWholeLira(values.amount)
    const input = {
      customerId: values.customerId,
      title: values.title.trim(),
      amount: amount.ok ? amount.digits : values.amount,
      validUntil: values.validUntil,
      scopeNote: values.scopeNote.trim() === '' ? null : values.scopeNote,
    }
    setBusy(true)
    try {
      const saved = quote
        ? await updateDraft(quote.id, quote.version, input)
        : await createQuote(input)
      await queryClient.invalidateQueries({ queryKey: quoteKeys.all })
      navigate(`/teklifler?teklif=${saved.id}`)
    } catch (error) {
      if (error instanceof ApiError && error.status === 400) {
        setErrors(serverFieldErrors(error))
      } else if (error instanceof ApiError && error.status === 409) {
        setFailure(error.detail ?? strings.quotes.changed)
      } else {
        setFailure(t.failed)
      }
    } finally {
      setBusy(false)
    }
  }

  const describe = (field: Field) => (errors[field] ? `${field}-error` : undefined)
  const error = (field: Field) =>
    errors[field] && (
      <span id={`${field}-error`} className="field-error">
        {errors[field]}
      </span>
    )

  return (
    <>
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
        <div className="form-row">
          <div className="field grow">
            <label htmlFor="customerId">{t.customer}</label>
            <select
              id="customerId"
              value={values.customerId}
              onChange={(e) => set('customerId', e.target.value)}
              aria-invalid={errors.customerId ? true : undefined}
              aria-describedby={
                [describe('customerId'), customersFailed && 'customers-failed']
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
          <button
            type="button"
            className="button-secondary button-tall"
            aria-expanded={addingCustomer}
            onClick={() => setAddingCustomer((v) => !v)}
          >
            {t.addCustomer}
          </button>
        </div>
        <div className="field">
          <label htmlFor="title">{t.title}</label>
          <input
            id="title"
            value={values.title}
            onChange={(e) => set('title', e.target.value)}
            aria-invalid={errors.title ? true : undefined}
            aria-describedby={describe('title')}
          />
          {error('title')}
        </div>
        <div className="form-row">
          <div className="field grow">
            <label htmlFor="amount">{t.amount}</label>
            <input
              id="amount"
              inputMode="numeric"
              value={values.amount}
              onChange={(e) => set('amount', e.target.value)}
              aria-invalid={errors.amount ? true : undefined}
              aria-describedby={describe('amount')}
            />
            {error('amount')}
          </div>
          <div className="field grow">
            <label htmlFor="validUntil">{t.validUntil}</label>
            <input
              id="validUntil"
              type="date"
              value={values.validUntil}
              onChange={(e) => set('validUntil', e.target.value)}
              aria-invalid={errors.validUntil ? true : undefined}
              aria-describedby={describe('validUntil')}
            />
            {error('validUntil')}
          </div>
        </div>
        <div className="field">
          <label htmlFor="scopeNote">{t.scopeNote}</label>
          <textarea
            id="scopeNote"
            rows={3}
            value={values.scopeNote}
            onChange={(e) => set('scopeNote', e.target.value)}
            aria-invalid={errors.scopeNote ? true : undefined}
            aria-describedby={describe('scopeNote')}
          />
          {error('scopeNote')}
        </div>
        <div className="actions">
          <button type="submit" className="button-primary" aria-disabled={busy ? true : undefined}>
            {busy ? t.saving : quote ? t.saveEdit : t.saveDraft}
          </button>
          <Link
            to={quote ? `/teklifler?teklif=${quote.id}` : '/teklifler'}
            className="button-secondary button-tall"
          >
            {t.cancel}
          </Link>
        </div>
      </form>
      {addingCustomer && (
        <CustomerForm
          idPrefix="new-customer"
          onCancel={() => setAddingCustomer(false)}
          onSaved={(customer) => {
            // AC-6: the new customer is selectable, and selected, at once; the rest of the form stays.
            queryClient.setQueryData(quoteKeys.customers, (old: typeof customers.data) => [
              ...(old ?? []),
              customer,
            ])
            setValues((v) => ({ ...v, customerId: customer.id }))
            setErrors((e) => {
              const rest = { ...e }
              delete rest.customerId
              return rest
            })
            setAddingCustomer(false)
            void queryClient.invalidateQueries({ queryKey: quoteKeys.customers })
          }}
        />
      )}
    </>
  )
}

/** S-3: a new quote, or a draft's R0 edited in place (spec 0003, R-1…R-3). */
export function QuoteFormPage() {
  const { id } = useParams()
  const query = useQuery({
    queryKey: quoteKeys.detail(id ?? ''),
    queryFn: () => getQuote(id ?? ''),
    enabled: id !== undefined,
    staleTime: 0,
  })
  const quote = useFormSource(id ?? '', query)

  let body
  if (id === undefined) body = <QuoteForm key="new" />
  else if (query.isPending || !query.isFetchedAfterMount)
    body = (
      <p role="status" className="small muted">
        {t.loading}
      </p>
    )
  else if (quote?.status !== 'Draft')
    body = (
      <div role="alert" className="alert alert-error">
        {quote ? t.notFound : quoteFailedText(query.error)}
      </div>
    )
  else body = <QuoteForm key={quote.id} quote={quote} />

  return (
    <AppShell title={strings.sections.teklifler}>
      <div className="page-head">
        <h1 className="page-title">
          {quote ? t.editTitle(quote.number) : id === undefined ? t.newTitle : t.editLoading}
        </h1>
        <p className="small muted">{id === undefined ? t.newNote : t.editNote}</p>
      </div>
      {body}
    </AppShell>
  )
}
