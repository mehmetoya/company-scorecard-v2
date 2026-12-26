import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState, type RefObject } from 'react'
import { Link, useSearchParams } from 'react-router'
import { ApiError } from '../api/client'
import {
  getPipeline,
  getQuote,
  quoteKeys,
  rereadQuoteIfStale,
  sendQuote,
  type PipelineFilters,
} from '../api/quotes'
import { shownData } from '../api/shownData'
import type { Pipeline, QuoteDetail, QuoteRow, StatusFilter } from '../api/types'
import { useMe } from '../auth/AuthProvider'
import { AppShell } from '../components/AppShell'
import { ApprovalLinkPanel } from '../components/ApprovalLinkPanel'
import { AssignQuoteDialog } from '../components/AssignQuoteDialog'
import { CloseQuoteDialog } from '../components/CloseQuoteDialog'
import { LoadFailed, quoteFailedText } from '../components/LoadFailed'
import { RevisionChain } from '../components/RevisionChain'
import { StaleNotice } from '../components/StaleNotice'
import { StatusBadge } from '../components/StatusBadge'
import { useKeptFocus } from '../components/useKeptFocus'
import { WinRatePanel } from '../components/WinRatePanel'
import { formatDate, formatMoney } from '../lib/format'
import { canAssignQuotes, canWriteQuotes } from '../sections'
import { strings } from '../strings.tr'

const t = strings.quotes

function Empty({ canWrite }: { canWrite: boolean }) {
  return (
    <div className="panel panel-center">
      <h2 className="panel-title-sm">{t.emptyTitle}</h2>
      <p className="panel-body">{t.emptyBody}</p>
      {canWrite && (
        <Link to="/teklifler/yeni" className="button-primary">
          {t.newQuote}
        </Link>
      )}
    </div>
  )
}

function QuoteTable({
  items,
  showResponsible,
  selectedId,
  onSelect,
}: {
  items: QuoteRow[]
  showResponsible: boolean
  selectedId: string | null
  onSelect: (id: string) => void
}) {
  return (
    <div className="table-box">
      <table className="quote-table">
        <caption>{t.caption}</caption>
        <thead>
          <tr>
            <th scope="col">{t.colQuote}</th>
            <th scope="col">{t.colCustomer}</th>
            {showResponsible && <th scope="col">{t.colResponsible}</th>}
            <th scope="col" className="num">
              {t.colAmount}
            </th>
            <th scope="col">{t.colStatus}</th>
            <th scope="col" className="num">
              {t.colAge}
            </th>
          </tr>
        </thead>
        <tbody>
          {items.map((q) => (
            <tr key={q.id} className={q.id === selectedId ? 'row-selected' : undefined}>
              <td>
                <button
                  type="button"
                  className="row-title"
                  onClick={() => onSelect(q.id)}
                  aria-pressed={q.id === selectedId}
                >
                  {q.title}
                </button>
                <div className="row-sub">{t.numberAndRevision(q.number, q.revision)}</div>
              </td>
              <td>{q.customerTitle}</td>
              {showResponsible && <td>{q.responsibleName}</td>}
              <td className="num strong">{formatMoney(q.amount)}</td>
              <td>
                <StatusBadge status={q.status} />
                {q.expired && <div className="row-flag">{t.expired}</div>}
                {q.status === 'Lost' && q.lossReason && (
                  <div className="row-sub">{t.lossReason(t.lossReasons[q.lossReason])}</div>
                )}
              </td>
              <td className="num">{q.ageDays === null ? '—' : t.age(q.ageDays)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

function ChainPanel({
  id,
  canWrite,
  canAssign,
}: {
  id: string
  canWrite: boolean
  canAssign: boolean
}) {
  const queryClient = useQueryClient()
  const query = useQuery({ queryKey: quoteKeys.detail(id), queryFn: () => getQuote(id) })
  const title = useRef<HTMLHeadingElement>(null)
  useKeptFocus(title)
  const closeButton = useRef<HTMLButtonElement>(null)
  const [closing, setClosing] = useState(false)
  const assignButton = useRef<HTMLButtonElement>(null)
  const [assigning, setAssigning] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  // Spec 0005: winning opened a job. The button that had focus is gone, so the message takes it.
  const [openedJob, setOpenedJob] = useState<string | null>(null)
  const openedMessage = useRef<HTMLParagraphElement>(null)
  useEffect(() => {
    if (openedJob) openedMessage.current?.focus()
  }, [openedJob])

  if (query.isPending)
    return (
      <p role="status" className="panel-text">
        {t.chainLoading}
      </p>
    )
  // A failed refetch keeps the quote it had: an open dialog and what was chosen in it stay.
  const quote = shownData(query)
  if (!quote) {
    // The dialogs were about a quote that is gone; the next read must not bring them back (B-40).
    if (closing) setClosing(false)
    if (assigning) setAssigning(false)
    return (
      <p id="chain-title" ref={title} role="alert" tabIndex={-1} className="panel-text">
        {quoteFailedText(query.error)}
      </p>
    )
  }
  const current = quote.revisions.at(-1)
  const open = quote.status === 'Draft' || quote.status === 'Sent' || quote.status === 'InRevision'

  const refresh = async (changed?: QuoteDetail) => {
    if (changed) queryClient.setQueryData(quoteKeys.detail(id), changed)
    await queryClient.invalidateQueries({ queryKey: quoteKeys.all })
  }

  // The quote may have been read again meanwhile, and the button gone with its old state.
  const giveFocusTo = (button: RefObject<HTMLButtonElement | null>) =>
    (button.current ?? title.current)?.focus()

  const onSend = async () => {
    if (busy) return
    setBusy(true)
    setFailure(null)
    try {
      const sent = await sendQuote(quote.id, quote.version)
      // The button goes with the state it was for.
      title.current?.focus()
      await refresh(sent)
    } catch (error) {
      rereadQuoteIfStale(queryClient, error)
      setFailure(
        error instanceof ApiError && error.status === 409
          ? (error.detail ?? t.changed)
          : t.sendFailed,
      )
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <h2 id="chain-title" ref={title} tabIndex={-1} className="chain-title">
        {t.chainTitle(quote.number)}
      </h2>
      <StaleNotice query={query} what="record" />
      <p className="chain-sub">
        {t.chainMeta(
          quote.title,
          quote.customerTitle,
          quote.responsibleName,
          current ? formatDate(current.validUntil) : '—',
        )}
      </p>
      {quote.wonAmount && (
        <p className="chain-sub strong">{t.wonAmount(formatMoney(quote.wonAmount))}</p>
      )}
      {openedJob && (
        <p ref={openedMessage} role="status" tabIndex={-1} className="alert alert-info job-opened">
          {strings.jobs.openedFromQuote(openedJob)}
        </p>
      )}
      {quote.job && (
        <p className="chain-sub">
          {strings.jobs.jobOfQuote}{' '}
          <Link to={`/isler?is=${quote.job.id}`} className="text-link">
            {strings.jobs.showJob(quote.job.number)}
          </Link>
        </p>
      )}
      <RevisionChain quote={quote} />
      <ApprovalLinkPanel
        key={quote.id}
        quote={quote}
        canWrite={canWrite}
        onChanged={(changed) => void refresh(changed)}
      />
      {failure && (
        <div role="alert" className="alert alert-error">
          {failure}
        </div>
      )}
      {canWrite && open && (
        <div className="actions">
          {quote.status === 'Draft' && (
            <Link to={`/teklifler/${quote.id}/duzenle`} className="button-secondary button-tall">
              {t.editDraft}
            </Link>
          )}
          {(quote.status === 'Draft' || quote.status === 'InRevision') && (
            <button
              type="button"
              className="button-secondary button-tall"
              aria-disabled={busy ? true : undefined}
              onClick={() => void onSend()}
            >
              {t.send}
            </button>
          )}
          {quote.status === 'Sent' && (
            <Link to={`/teklifler/${quote.id}/revizyon`} className="button-secondary button-tall">
              {t.addRevision}
            </Link>
          )}
          {quote.status === 'InRevision' && (
            <Link to={`/teklifler/${quote.id}/revizyon`} className="button-secondary button-tall">
              {t.editRevision}
            </Link>
          )}
          <button
            ref={closeButton}
            type="button"
            className="button-secondary button-tall"
            onClick={() => setClosing(true)}
          >
            {t.close}
          </button>
          {canAssign && (
            <button
              ref={assignButton}
              type="button"
              className="button-secondary button-tall"
              onClick={() => setAssigning(true)}
            >
              {strings.assignDialog.open}
            </button>
          )}
        </div>
      )}
      <p className="chain-foot">{t.chainNote}</p>
      {closing && (
        <CloseQuoteDialog
          quote={quote}
          onClose={() => {
            setClosing(false)
            giveFocusTo(closeButton)
          }}
          onClosed={(closed) => {
            setClosing(false)
            // The buttons go with the open quote; the message about the job takes the focus itself.
            title.current?.focus()
            setOpenedJob(closed.job?.number ?? null)
            void refresh(closed)
          }}
        />
      )}
      {assigning && (
        <AssignQuoteDialog
          quote={quote}
          onClose={() => {
            setAssigning(false)
            giveFocusTo(assignButton)
          }}
          onAssigned={(assigned) => {
            setAssigning(false)
            giveFocusTo(assignButton)
            void refresh(assigned)
          }}
        />
      )}
    </>
  )
}

function Head({ data }: { data: Pipeline | undefined }) {
  return (
    <div className="page-head">
      <h1 className="page-title">
        {data
          ? t.headSummary(data.summary.openCount, formatMoney(data.summary.openTotal))
          : t.headTitle}
      </h1>
      <p className="small muted">{t.headNote}</p>
    </div>
  )
}

/** S-1, S-2, S-7, S-8 (spec 0003, R-5). */
export function QuotePipelinePage() {
  const me = useMe()
  const canWrite = canWriteQuotes(me.role)
  const showResponsible = me.role !== 'Sales'
  const [params, setParams] = useSearchParams()
  const [filters, setFilters] = useState<PipelineFilters>({
    status: 'all',
    responsible: '',
    search: '',
  })
  const selectedId = params.get('teklif')
  const query = useQuery({
    queryKey: quoteKeys.pipeline(filters),
    queryFn: () => getPipeline(filters),
    staleTime: 0,
    gcTime: 0,
    placeholderData: (previous) => previous,
  })
  const data = shownData(query)
  const filtered = filters.status !== 'all' || filters.responsible !== '' || filters.search !== ''

  let body
  if (query.isPending) {
    body = (
      <p role="status" className="small muted">
        {t.loading}
      </p>
    )
    // A failed refetch keeps the list it had, and with it the open chain and its dialogs.
  } else if (!data) {
    body = (
      <LoadFailed title={t.errorTitle} error={query.error} onRetry={() => void query.refetch()} />
    )
  } else if (data.items.length === 0 && !filtered) {
    body = <Empty canWrite={canWrite} />
  } else {
    body = (
      <>
        <div className="toolbar">
          <div className="filters">
            <div className="field">
              <label htmlFor="filter-status">{t.filterStatus}</label>
              <select
                id="filter-status"
                value={filters.status}
                onChange={(e) => setFilters({ ...filters, status: e.target.value as StatusFilter })}
              >
                <option value="all">{t.filterAll}</option>
                <option value="open">{t.filterOpen}</option>
                <option value="closed">{t.filterClosed}</option>
              </select>
            </div>
            {showResponsible && (
              <div className="field">
                <label htmlFor="filter-responsible">{t.filterResponsible}</label>
                <select
                  id="filter-responsible"
                  value={filters.responsible}
                  onChange={(e) => setFilters({ ...filters, responsible: e.target.value })}
                >
                  <option value="">{t.filterAll}</option>
                  {data.responsibles.map((r) => (
                    <option key={r.id} value={r.id}>
                      {r.name}
                    </option>
                  ))}
                </select>
              </div>
            )}
            <div className="field">
              <label htmlFor="filter-search">{t.search}</label>
              <input
                id="filter-search"
                type="search"
                placeholder={t.searchPlaceholder}
                maxLength={200}
                value={filters.search}
                onChange={(e) => setFilters({ ...filters, search: e.target.value })}
              />
            </div>
          </div>
          {canWrite && (
            <div className="actions">
              <Link to="/teklifler/ice-aktar" className="button-secondary button-tall">
                {strings.imports.link}
              </Link>
              <Link to="/teklifler/yeni" className="button-primary">
                {t.newQuote}
              </Link>
            </div>
          )}
        </div>
        <div className="pipeline">
          <div className="pipeline-list">
            {data.items.length === 0 ? (
              <p className="panel panel-text">{t.noMatch}</p>
            ) : (
              <QuoteTable
                items={data.items}
                showResponsible={showResponsible}
                selectedId={selectedId}
                onSelect={(id) => setParams({ teklif: id })}
              />
            )}
          </div>
          <section className="panel pipeline-side" aria-labelledby="chain-title">
            {selectedId ? (
              <ChainPanel
                key={selectedId}
                id={selectedId}
                canWrite={canWrite}
                canAssign={canAssignQuotes(me.role)}
              />
            ) : (
              <p id="chain-title" className="panel-text">
                {t.selectHint}
              </p>
            )}
          </section>
        </div>
      </>
    )
  }

  return (
    <AppShell title={strings.sections.teklifler}>
      <Head data={data} />
      {data && <WinRatePanel rate={data.winRate} />}
      <StaleNotice query={query} what="list" />
      {body}
    </AppShell>
  )
}
