import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useId, useRef, useState, type FormEvent } from 'react'
import { Link, NavLink } from 'react-router'
import { ApiError } from '../api/client'
import {
  IMPORT_MAX_BYTES,
  downloadTemplate,
  previewImport,
  saveImport,
  type ImportKind,
} from '../api/import'
import type { ImportReport, ImportRow, Role } from '../api/types'
import { useMe } from '../auth/AuthProvider'
import { AppShell } from '../components/AppShell'
import { formatDate, formatMoney } from '../lib/format'
import { formatPeriod } from '../lib/period'
import { canWriteQuotes, sections } from '../sections'
import { strings } from '../strings.tr'

const t = strings.imports

const lists: Record<ImportKind, string> = {
  customers: '/musteriler',
  quotes: '/teklifler',
  expenses: '/giderler',
}

const sectionKeys = { customers: 'musteriler', quotes: 'teklifler', expenses: 'giderler' } as const

/** Spec 0012, R-7: Owner and Sales import customers and quotes, Owner and Finance expenses. */
function kindsFor(role: Role): ImportKind[] {
  const readsExpenses = sections.find((s) => s.key === 'giderler')?.roles.includes(role)
  return [
    ...(canWriteQuotes(role) ? (['customers', 'quotes'] as const) : []),
    ...(readsExpenses ? (['expenses'] as const) : []),
  ]
}

interface Column {
  label: string
  num?: boolean
  /** A date or our own words, which break between words only; what a user wrote may break anywhere. */
  plain?: boolean
  show: (cells: ImportRow['cells']) => string
  sub?: (cells: ImportRow['cells']) => string | null
}

const at = (cells: ImportRow['cells'], index: number) => cells[index] ?? null
const text = (index: number) => (cells: ImportRow['cells']) => at(cells, index) ?? '—'
const date = (index: number) => (cells: ImportRow['cells']) => formatDate(at(cells, index) ?? '')
const money = (index: number) => (cells: ImportRow['cells']) => formatMoney(at(cells, index) ?? '')

/** What the preview shows of the template's columns, in the template's order (cells). */
const columns: Record<ImportKind, Column[]> = {
  customers: [
    { label: strings.customers.titleField, show: text(0) },
    { label: strings.customers.contactName, show: text(1) },
    { label: strings.customers.email, show: text(2) },
    { label: strings.customers.phone, show: text(3) },
    { label: strings.customers.tags, show: (cells) => at(cells, 4) || '—' },
  ],
  quotes: [
    { label: strings.quotes.colCustomer, show: text(0) },
    {
      label: strings.quotes.colQuote,
      show: text(1),
      sub: (cells) => {
        const email = at(cells, 5)
        return email && t.responsible(email)
      },
    },
    { label: strings.quotes.colAmount, num: true, show: money(2) },
    { label: t.validity, plain: true, show: date(3) },
    {
      label: strings.quotes.colStatus,
      plain: true,
      show: (cells) => {
        const sentOn = at(cells, 4)
        return sentOn ? t.sent(formatDate(sentOn)) : t.draft
      },
    },
  ],
  expenses: [
    { label: strings.expenses.colDate, plain: true, show: date(0) },
    { label: strings.expenses.colCategory, show: text(1) },
    { label: strings.expenses.colDescription, show: text(3) },
    {
      label: strings.expenses.colRecurrence,
      plain: true,
      show: (cells) => {
        const last = at(cells, 5)
        return last ? t.monthlyUntil(formatPeriod(last)) : text(4)(cells)
      },
    },
    { label: strings.expenses.colAmount, num: true, show: money(2) },
  ],
}

function ErrorTable({ report }: { report: ImportReport }) {
  const { errors, errorCount } = report
  return (
    <div className="table-box">
      <table className="quote-table">
        <caption>
          {errors.length < errorCount
            ? t.errorsCaptionFirst(errors.length, errorCount)
            : t.errorsCaption(errorCount)}
        </caption>
        <thead>
          <tr>
            <th scope="col">{t.colRow}</th>
            <th scope="col">{t.colColumn}</th>
            <th scope="col">{t.colValue}</th>
            <th scope="col">{t.colProblem}</th>
          </tr>
        </thead>
        <tbody>
          {errors.map((e) => (
            <tr key={`${e.row}-${e.column}`}>
              <td className="strong">{e.row}</td>
              <td>{`${e.column} · ${e.header}`}</td>
              <td className="wrap">{e.value || <span className="muted">{t.blankCell}</span>}</td>
              <td className="wrap">{e.message}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

function PreviewTable({ kind, report }: { kind: ImportKind; report: ImportReport }) {
  return (
    <div className="table-box">
      <table className="quote-table">
        <caption>
          {report.rows.length < report.rowCount
            ? t.previewCaptionFirst(report.rows.length)
            : t.previewCaption}
        </caption>
        <thead>
          <tr>
            <th scope="col">{t.colRow}</th>
            {columns[kind].map((c) => (
              <th key={c.label} scope="col" className={c.num ? 'num' : undefined}>
                {c.label}
              </th>
            ))}
            <th scope="col">{t.colResult}</th>
          </tr>
        </thead>
        <tbody>
          {report.rows.map((row) => (
            <tr key={row.row}>
              <td>{row.row}</td>
              {columns[kind].map((c) => {
                const sub = c.sub?.(row.cells)
                return (
                  <td key={c.label} className={c.num ? 'num' : c.plain ? undefined : 'wrap'}>
                    {c.show(row.cells)}
                    {sub && <div className="row-sub muted">{sub}</div>}
                  </td>
                )
              })}
              <td className={row.skipped ? 'muted' : 'strong'}>
                {row.skipped ? t.isSkipped : t.isNew}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

/** "4, 7, 9 …": the rows the preview table may be too short to show. */
function rowList(rows: number[]): string {
  const shown = rows.slice(0, 10).join(', ')
  return rows.length > 10 ? `${shown} …` : shown
}

/** S-1…S-6 (spec 0012): template, upload, preview, confirmation, result. */
export function ImportPage({ kind }: { kind: ImportKind }) {
  const me = useMe()
  const queryClient = useQueryClient()
  const k = t.kinds[kind]
  const [chosen, setChosen] = useState<File | null>(null)
  /** The bytes that were previewed; the same ones are saved, whatever happens to the file (plan 0012, R-13). */
  const [bytes, setBytes] = useState<ArrayBuffer | null>(null)
  const [report, setReport] = useState<ImportReport | null>(null)
  const [fileError, setFileError] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState<'template' | 'preview' | 'save' | null>(null)
  const fileInput = useRef<HTMLInputElement>(null)
  const result = useRef<HTMLHeadingElement>(null)
  const hadReport = useRef(false)
  const id = useId()

  // The answer replaces what the user acted on: the focus and the screen reader go to its heading. When
  // the answer goes away, with its buttons, they go to the file field, where the next one starts.
  useEffect(() => {
    if (report) result.current?.focus()
    else if (hadReport.current) fileInput.current?.focus()
    hadReport.current = report !== null
  }, [report])
  useEffect(() => {
    if (fileError) fileInput.current?.focus()
  }, [fileError])

  const startOver = () => {
    setReport(null)
    setBytes(null)
    setChosen(null)
    setFileError(null)
    setFailure(null)
  }

  const download = async () => {
    setBusy('template')
    setFailure(null)
    try {
      await downloadTemplate(kind, k.fileName)
    } catch {
      setFailure(t.downloadFailed)
    } finally {
      setBusy(null)
    }
  }

  const refuse = (message: string) => {
    setReport(null)
    setFileError(message)
  }

  /** What went wrong with a file the server did not read, or a request it did not answer. */
  const explain = (error: unknown, otherwise: string) => {
    const refusal = error instanceof ApiError ? error.fields.file?.[0] : undefined
    if (refusal) {
      setFailure(t.refused)
      refuse(refusal)
      return
    }
    setReport(null)
    if (error instanceof ApiError && error.code === 'import_changed') setFailure(t.changed)
    else if (error instanceof ApiError && error.status === 429) setFailure(t.rateLimited)
    else setFailure(otherwise)
  }

  const preview = async (event: FormEvent) => {
    event.preventDefault()
    setFailure(null)
    setFileError(null)
    if (!chosen) return refuse(t.fileRequired)
    if (!/\.xlsx$/i.test(chosen.name)) return refuse(t.fileType)
    if (chosen.size > IMPORT_MAX_BYTES) return refuse(t.fileTooLarge)
    setBusy('preview')
    try {
      let read: ArrayBuffer
      try {
        read = await chosen.arrayBuffer()
      } catch {
        // The browser refuses a file that was saved again after it was chosen.
        return refuse(t.fileUnreadable)
      }
      setReport(await previewImport(kind, read))
      setBytes(read)
    } catch (error) {
      explain(error, t.previewFailed)
    } finally {
      setBusy(null)
    }
  }

  const save = async () => {
    if (!bytes) return
    setBusy('save')
    setFailure(null)
    try {
      const saved = await saveImport(kind, bytes)
      setReport(saved)
      if (saved.saved) await queryClient.invalidateQueries()
    } catch (error) {
      explain(error, t.saveUnknown)
    } finally {
      // The upload form comes back with an empty field: the file it does not show is not chosen.
      setChosen(null)
      setBusy(null)
    }
  }

  const heading = (title: string) => (
    <h2 ref={result} tabIndex={-1} className="form-heading" aria-describedby={`${id}-summary`}>
      {title}
    </h2>
  )

  let outcome = null
  if (report?.saved) {
    outcome = (
      <div className="panel panel-center">
        {heading(k.saved(report.newCount))}
        <p id={`${id}-summary`} className="panel-body">
          {report.skippedCount > 0 && `${t.skippedAfter(report.skippedCount)} `}
          {t.again}
        </p>
        <div className="actions">
          <Link to={lists[kind]} className="button-primary">
            {k.list}
          </Link>
          <button type="button" className="button-secondary button-tall" onClick={startOver}>
            {t.another}
          </button>
        </div>
      </div>
    )
  } else if (report && report.errorCount > 0) {
    outcome = (
      <>
        {heading(t.errorsTitle)}
        <div id={`${id}-summary`} className="alert alert-error">
          {t.errorsSummary(report.errorCount)} <strong>{t.nothingSaved}</strong> {t.errorsFix}
        </div>
        <ErrorTable report={report} />
      </>
    )
  } else if (report && report.newCount === 0) {
    outcome = (
      <>
        {heading(t.nothingNewTitle)}
        <div id={`${id}-summary`} className="alert alert-info">
          {t.nothingNew(report.rowCount)}
        </div>
      </>
    )
  } else if (report) {
    outcome = (
      <>
        {heading(t.previewTitle)}
        <div id={`${id}-summary`} className="alert alert-info">
          {chosen?.name}: <strong>{k.fresh(report.newCount)}</strong>
          {report.newTotal && (
            <>
              , {t.total} <strong>{formatMoney(report.newTotal)}</strong>
            </>
          )}
          .
          {report.skippedCount > 0 &&
            ` ${t.skippedInfo(report.skippedCount, rowList(report.skippedRows))}`}
          {report.ignoredColumns.length > 0 && ` ${t.ignored(report.ignoredColumns.join(', '))}`}
        </div>
        <PreviewTable kind={kind} report={report} />
        <div className="actions">
          <button
            type="button"
            className="button-primary"
            disabled={busy !== null}
            onClick={() => void save()}
          >
            {busy === 'save' ? t.saving : k.save(report.newCount)}
          </button>
          <button
            type="button"
            className="button-secondary button-tall"
            disabled={busy !== null}
            onClick={startOver}
          >
            {t.cancel}
          </button>
        </div>
      </>
    )
  }

  // A preview without errors asks one question; the upload form comes back with the answer to it.
  const asking = report !== null && report.errorCount === 0 && report.newCount > 0
  const described = [`${id}-hint`, fileError && `${id}-error`].filter(Boolean).join(' ')

  return (
    <AppShell title={strings.sections[sectionKeys[kind]]}>
      <div className="page-head">
        <h1 className="page-title">{t.title}</h1>
        <p className="small muted">{t.note}</p>
      </div>
      <nav aria-label={t.tabsLabel} className="tabs">
        {kindsFor(me.role).map((other) => (
          <NavLink key={other} to={`${lists[other]}/ice-aktar`} end className="tab">
            {t.kinds[other].tab}
          </NavLink>
        ))}
      </nav>
      {failure && (
        <div role="alert" className="alert alert-error">
          {failure}
        </div>
      )}
      {outcome}
      {!report && (
        <section className="panel form-panel import-step" aria-labelledby={`${id}-step1`}>
          <h2 id={`${id}-step1`} className="form-heading">
            {t.step1}
          </h2>
          <p className="import-text">{k.columns}</p>
          <div className="actions">
            <button
              type="button"
              className="button-secondary button-tall"
              disabled={busy !== null}
              onClick={() => void download()}
            >
              {busy === 'template' ? t.downloading : k.template}
            </button>
          </div>
        </section>
      )}
      {!asking && (
        <form
          className="panel form-panel import-step"
          noValidate
          onSubmit={(e) => void preview(e)}
          aria-labelledby={`${id}-step2`}
        >
          <h2 id={`${id}-step2`} className="form-heading">
            {t.step2}
          </h2>
          <div className="field">
            <label htmlFor={`${id}-file`}>{t.file}</label>
            <input
              ref={fileInput}
              id={`${id}-file`}
              type="file"
              accept=".xlsx"
              // Another file chosen now would lend its name to the preview of this one.
              disabled={busy === 'preview'}
              aria-invalid={fileError ? true : undefined}
              aria-describedby={described}
              onChange={(e) => {
                setChosen(e.target.files?.[0] ?? null)
                setFileError(null)
                setFailure(null)
              }}
            />
            {fileError && (
              <span id={`${id}-error`} className="field-error">
                {fileError}
              </span>
            )}
            <span id={`${id}-hint`} className="field-hint">
              {t.fileHint}
            </span>
          </div>
          <div className="actions">
            <button type="submit" className="button-primary" disabled={busy !== null}>
              {busy === 'preview' ? t.reading : t.preview}
            </button>
          </div>
        </form>
      )}
    </AppShell>
  )
}
