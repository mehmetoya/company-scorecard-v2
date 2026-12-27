import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { ApiError } from '../api/client'
import { addRevision, getQuote, quoteKeys, updateRevision } from '../api/quotes'
import type { QuoteDetail } from '../api/types'
import { useFormSource } from '../api/useFormSource'
import { AppShell } from '../components/AppShell'
import { quoteFailedText } from '../components/LoadFailed'
import { RevisionChain } from '../components/RevisionChain'
import { StatusBadge } from '../components/StatusBadge'
import { moneyToInput, parseWholeLira } from '../lib/format'
import { strings } from '../strings.tr'
import { serverFieldErrors } from './QuoteFormPage'

const t = strings.revision
const f = strings.quoteForm

type Field = 'amount' | 'validUntil' | 'scopeNote'
type Errors = Partial<Record<Field, string>>

const amountMessages = {
  required: f.amountRequired,
  notNumber: f.amountNotNumber,
  cents: f.amountCents,
  notPositive: f.amountPositive,
} as const

function RevisionForm({ quote: opened }: { quote: QuoteDetail }) {
  // The fields are a copy, so the version saved with them comes from the same copy: a newer one read
  // meanwhile must end in a 409, not in these fields replacing someone else's change (B-28).
  const [quote] = useState(opened)
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const current = quote.revisions.at(-1)
  // Sent: the next revision is opened; in revision: the open (unsent) one is edited (R-3).
  const editing = quote.status === 'InRevision'
  const number = editing ? (current?.number ?? 0) : (current?.number ?? 0) + 1
  const [values, setValues] = useState<Record<Field, string>>({
    amount: current ? moneyToInput(current.amount) : '',
    validUntil: current?.validUntil ?? '',
    scopeNote: current?.scopeNote ?? '',
  })
  const [errors, setErrors] = useState<Errors>({})
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const errorCount = Object.keys(errors).length

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    const found: Errors = {}
    const amount = parseWholeLira(values.amount)
    if (!amount.ok) found.amount = amountMessages[amount.reason]
    if (!values.validUntil) found.validUntil = f.validUntilRequired
    if (values.scopeNote.length > 2000) found.scopeNote = f.noteTooLong
    setErrors(found)
    setFailure(null)
    if (Object.keys(found).length > 0 || !amount.ok) return
    const input = {
      amount: amount.digits,
      validUntil: values.validUntil,
      scopeNote: values.scopeNote.trim() === '' ? null : values.scopeNote,
    }
    setBusy(true)
    try {
      const saved = editing
        ? await updateRevision(quote.id, quote.version, input)
        : await addRevision(quote.id, quote.version, input)
      await queryClient.invalidateQueries({ queryKey: quoteKeys.all })
      navigate(`/teklifler?teklif=${saved.id}`)
    } catch (error) {
      if (error instanceof ApiError && error.status === 400) {
        setErrors(serverFieldErrors(error))
      } else if (error instanceof ApiError && error.status === 409) {
        setFailure(error.detail ?? strings.quotes.changed)
      } else {
        setFailure(f.failed)
      }
    } finally {
      setBusy(false)
    }
  }

  const a11y = (name: Field) => ({
    id: name,
    value: values[name],
    'aria-invalid': errors[name] ? true : undefined,
    'aria-describedby': errors[name] ? `${name}-error` : undefined,
  })
  const set = (name: Field) => (e: { target: { value: string } }) =>
    setValues({ ...values, [name]: e.target.value })
  const error = (name: Field) =>
    errors[name] && (
      <span id={`${name}-error`} className="field-error">
        {errors[name]}
      </span>
    )

  return (
    <div className="pipeline">
      <form
        className="panel form-panel pipeline-list"
        noValidate
        onSubmit={(e) => void submit(e)}
        aria-labelledby="revision-heading"
      >
        <h2 id="revision-heading" className="form-heading">
          {editing ? t.editTitle(number) : t.newTitle(number)}
        </h2>
        <p className="small muted">
          {editing ? t.editNote(number) : t.newNote(number - 1, number)}
        </p>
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
            <label htmlFor="amount">{f.amount}</label>
            <input inputMode="numeric" {...a11y('amount')} onChange={set('amount')} />
            {error('amount')}
          </div>
          <div className="field grow">
            <label htmlFor="validUntil">{f.validUntil}</label>
            <input type="date" {...a11y('validUntil')} onChange={set('validUntil')} />
            {error('validUntil')}
          </div>
        </div>
        <div className="field">
          <label htmlFor="scopeNote">{f.scopeNoteShort}</label>
          <textarea rows={3} {...a11y('scopeNote')} onChange={set('scopeNote')} />
          {error('scopeNote')}
        </div>
        <div className="actions">
          <button type="submit" className="button-primary" aria-disabled={busy ? true : undefined}>
            {t.save}
          </button>
          <Link to={`/teklifler?teklif=${quote.id}`} className="button-secondary button-tall">
            {f.cancel}
          </Link>
        </div>
      </form>
      <section className="panel pipeline-side" aria-labelledby="chain-heading">
        <h2 id="chain-heading" className="chain-title">
          {t.chain}
        </h2>
        <RevisionChain quote={quote} upTo={editing ? number - 1 : undefined} />
      </section>
    </div>
  )
}

/** S-4 (spec 0003, R-3): add a revision to a sent quote, or edit the open one. */
export function RevisionPage() {
  const { id = '' } = useParams()
  const query = useQuery({
    queryKey: quoteKeys.detail(id),
    queryFn: () => getQuote(id),
    staleTime: 0,
  })
  const quote = useFormSource(id, query)
  const allowed = quote && (quote.status === 'Sent' || quote.status === 'InRevision')

  return (
    <AppShell title={strings.sections.teklifler}>
      <div className="page-head">
        <h1 className="page-title">{quote ? `${quote.number} · ${quote.title}` : f.loading}</h1>
        {quote && (
          <p className="small muted">
            {t.meta(quote.customerTitle, quote.responsibleName)} ·{' '}
            <StatusBadge status={quote.status} />
            {quote.ageDays !== null && ` · ${strings.quotes.age(quote.ageDays)}`}
          </p>
        )}
      </div>
      {query.isPending || !query.isFetchedAfterMount ? (
        <p role="status" className="small muted">
          {f.loading}
        </p>
      ) : !quote ? (
        <div role="alert" className="alert alert-error">
          {quoteFailedText(query.error)}
        </div>
      ) : allowed ? (
        <RevisionForm key={quote.id} quote={quote} />
      ) : (
        <div role="alert" className="alert alert-error">
          {t.notAllowed}
        </div>
      )}
    </AppShell>
  )
}
