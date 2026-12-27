import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../api/client'
import { createCustomer, getCustomers, quoteKeys, updateCustomer } from '../api/quotes'
import { shownData } from '../api/shownData'
import type { Customer, CustomerInput } from '../api/types'
import { useMe } from '../auth/AuthProvider'
import { AppShell } from '../components/AppShell'
import { LoadFailed } from '../components/LoadFailed'
import { StaleNotice } from '../components/StaleNotice'
import { hasTag, parseTags, tagKey, tagsInUse } from '../lib/tags'
import { canWriteQuotes } from '../sections'
import { strings } from '../strings.tr'

const t = strings.customers

type Field = 'title' | 'contactName' | 'email' | 'phone' | 'tags'

function check(values: Record<Field, string>): Partial<Record<Field, string>> {
  const errors: Partial<Record<Field, string>> = {}
  const title = values.title.trim()
  if (!title) errors.title = t.titleRequired
  else if (title.length > 200) errors.title = t.titleTooLong
  if (values.email.trim() && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(values.email.trim()))
    errors.email = t.emailInvalid
  const tags = parseTags(values.tags)
  if (tags.error) errors.tags = tags.error
  return errors
}

const blank = (value: string) => (value.trim() === '' ? null : value.trim())

/**
 * S-6's customer card form; the quote form opens the same form to add a customer without
 * leaving the quote (spec 0003, R-6).
 */
export function CustomerForm({
  customer,
  idPrefix,
  onSaved,
  onCancel,
}: {
  customer?: Customer
  idPrefix: string
  onSaved: (saved: Customer) => void
  onCancel?: () => void
}) {
  const [values, setValues] = useState<Record<Field, string>>({
    title: customer?.title ?? '',
    contactName: customer?.contactName ?? '',
    email: customer?.email ?? '',
    phone: customer?.phone ?? '',
    tags: customer?.tags.join(', ') ?? '',
  })
  const [errors, setErrors] = useState<Partial<Record<Field, string>>>({})
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    event.stopPropagation()
    if (busy) return
    const found = check(values)
    setErrors(found)
    setFailure(null)
    if (Object.keys(found).length > 0) return
    const input: CustomerInput = {
      title: values.title.trim(),
      contactName: blank(values.contactName),
      email: blank(values.email),
      phone: blank(values.phone),
    }
    // Sent only when they change: tags someone else edited meanwhile are not put back (plan 0012, R-12).
    const { tags } = parseTags(values.tags)
    if (tags.join() !== (customer?.tags ?? []).join()) input.tags = tags
    setBusy(true)
    try {
      const saved = customer
        ? await updateCustomer(customer.id, input)
        : await createCustomer(input)
      onSaved(saved)
    } catch (error) {
      if (error instanceof ApiError && error.code === 'customer_title_taken') {
        setErrors({ title: t.duplicate })
      } else if (error instanceof ApiError && error.status === 400) {
        setErrors(
          Object.fromEntries(
            Object.entries(error.fields).map(([field, messages]) => [field, messages[0]]),
          ),
        )
      } else {
        setFailure(t.failed)
      }
    } finally {
      setBusy(false)
    }
  }

  const input = (field: Field, label: string, type = 'text', hint?: string) => {
    const id = `${idPrefix}-${field}`
    const described = [hint && `${id}-hint`, errors[field] && `${id}-error`].filter(Boolean)
    return (
      <div className="field">
        <label htmlFor={id}>{label}</label>
        <input
          id={id}
          type={type}
          value={values[field]}
          onChange={(e) => setValues({ ...values, [field]: e.target.value })}
          aria-invalid={errors[field] ? true : undefined}
          aria-describedby={described.length > 0 ? described.join(' ') : undefined}
        />
        {hint && (
          <span id={`${id}-hint`} className="field-hint">
            {hint}
          </span>
        )}
        {errors[field] && (
          <span id={`${id}-error`} className="field-error">
            {errors[field]}
          </span>
        )}
      </div>
    )
  }

  return (
    <form
      className="panel form-panel"
      noValidate
      onSubmit={(e) => void submit(e)}
      aria-labelledby={`${idPrefix}-heading`}
    >
      <h2 id={`${idPrefix}-heading`} className="form-heading">
        {customer ? t.editTitle : t.newTitle}
      </h2>
      {failure && (
        <div role="alert" className="alert alert-error">
          {failure}
        </div>
      )}
      {input('title', t.titleField)}
      {input('contactName', t.contactName)}
      {input('email', t.email, 'email')}
      {input('phone', t.phone, 'tel')}
      {input('tags', t.tags, 'text', t.tagsHint)}
      <div className="actions">
        <button type="submit" className="button-primary" aria-disabled={busy ? true : undefined}>
          {t.save}
        </button>
        {onCancel && (
          <button type="button" className="button-secondary button-tall" onClick={onCancel}>
            {t.cancel}
          </button>
        )}
      </div>
    </form>
  )
}

function contact(c: Customer): string {
  const parts = [c.contactName, c.email, c.phone].filter((p): p is string => !!p)
  return parts.length === 0 ? '—' : parts.join(' · ')
}

/** S-6 (spec 0003, R-6): Owner and Sales add and edit; Finance reads. */
export function CustomersPage() {
  const me = useMe()
  const canWrite = canWriteQuotes(me.role)
  const queryClient = useQueryClient()
  const query = useQuery({ queryKey: quoteKeys.customers, queryFn: getCustomers })
  const [editing, setEditing] = useState<Customer | null>(null)
  const [saved, setSaved] = useState<string | null>(null)
  const [tag, setTag] = useState('')

  const onSaved = async (customer: Customer) => {
    setEditing(null)
    setSaved(t.saved(customer.title))
    await queryClient.invalidateQueries({ queryKey: quoteKeys.customers })
  }

  const data = shownData(query)
  const tags = tagsInUse(data ?? [])
  // The last customer with the chosen tag may lose it; the list then shows everyone again.
  const chosen = tags.find((name) => tagKey(name) === tag)
  const shown = chosen ? data?.filter((c) => hasTag(c, tag)) : data
  let list
  if (query.isPending) {
    list = (
      <p role="status" className="small muted">
        {t.loading}
      </p>
    )
  } else if (!shown) {
    list = (
      <LoadFailed title={t.errorTitle} error={query.error} onRetry={() => void query.refetch()} />
    )
  } else {
    list = (
      <div className="table-box">
        <table className="quote-table">
          <caption>
            {chosen ? t.captionTagged(shown.length, chosen) : t.caption(shown.length)}
          </caption>
          <thead>
            <tr>
              <th scope="col">{t.colTitle}</th>
              <th scope="col">{t.colContact}</th>
              <th scope="col">{t.colOpen}</th>
              {canWrite && (
                <th scope="col">
                  <span className="visually-hidden">{t.colAction}</span>
                </th>
              )}
            </tr>
          </thead>
          <tbody>
            {shown.map((c) => (
              <tr key={c.id}>
                <td>
                  <span className="strong">{c.title}</span>
                  {c.tags.length > 0 && (
                    <ul className="tags" aria-label={t.tagsOf(c.title)}>
                      {c.tags.map((name) => (
                        <li key={name} className="tag">
                          {name}
                        </li>
                      ))}
                    </ul>
                  )}
                </td>
                <td>{contact(c)}</td>
                <td>{c.openQuoteCount === 0 ? '—' : t.openCount(c.openQuoteCount)}</td>
                {canWrite && (
                  <td>
                    <button
                      type="button"
                      className="link-button"
                      aria-label={t.editLabel(c.title)}
                      onClick={() => {
                        setSaved(null)
                        setEditing(c)
                      }}
                    >
                      {t.edit}
                    </button>
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
        {shown.length === 0 && <p className="panel-text">{t.empty}</p>}
      </div>
    )
  }

  return (
    <AppShell title={t.title}>
      <div className="page-head">
        <h1 className="page-title">{t.title}</h1>
        <p className="small muted">{t.note}</p>
      </div>
      <p role="status" className="visually-hidden">
        {saved ?? ''}
      </p>
      {(canWrite || tags.length > 0) && (
        <div className="toolbar">
          <div className="filters">
            {tags.length > 0 && (
              <div className="field">
                <label htmlFor="filter-tag">{t.filterTag}</label>
                <select
                  id="filter-tag"
                  value={chosen ? tag : ''}
                  onChange={(e) => setTag(e.target.value)}
                >
                  <option value="">{t.allTags}</option>
                  {tags.map((name) => (
                    <option key={name} value={tagKey(name)}>
                      {name}
                    </option>
                  ))}
                </select>
              </div>
            )}
          </div>
          {canWrite && (
            <Link to="/musteriler/ice-aktar" className="button-secondary button-tall">
              {strings.imports.link}
            </Link>
          )}
        </div>
      )}
      <StaleNotice query={query} what="list" />
      <div className="pipeline">
        <div className="pipeline-list">{list}</div>
        {canWrite && (
          <div className="pipeline-side-plain">
            <CustomerForm
              key={editing?.id ?? 'new'}
              customer={editing ?? undefined}
              idPrefix="customer"
              onSaved={(c) => void onSaved(c)}
              onCancel={editing ? () => setEditing(null) : undefined}
            />
          </div>
        )}
      </div>
    </AppShell>
  )
}
