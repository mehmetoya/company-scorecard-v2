import type { ReactNode } from 'react'
import { Navigate, type RouteObject } from 'react-router'
import { useMe } from './auth/AuthProvider'
import { RequireAuth } from './auth/RequireAuth'
import { CollectionsPage } from './pages/CollectionsPage'
import { CustomersPage } from './pages/CustomersPage'
import { ExpenseFormPage } from './pages/ExpenseFormPage'
import { ExpensesPage } from './pages/ExpensesPage'
import { ForbiddenPage } from './pages/ForbiddenPage'
import { ImportPage } from './pages/ImportPage'
import { JobFormPage } from './pages/JobFormPage'
import { JobsPage } from './pages/JobsPage'
import { LoginPage } from './pages/LoginPage'
import { PlanEditPage } from './pages/PlanEditPage'
import { QuoteFormPage } from './pages/QuoteFormPage'
import { QuotePipelinePage } from './pages/QuotePipelinePage'
import { RevisionPage } from './pages/RevisionPage'
import { ScorecardPage } from './pages/ScorecardPage'
import { SetPasswordPage } from './pages/SetPasswordPage'
import { TargetsPage } from './pages/TargetsPage'
import { UsersPage } from './pages/UsersPage'
import type { Role } from './api/types'
import { canWriteJobs, canWriteQuotes, sections, type Section } from './sections'

/** Not permitted → S-7; permitted but not built yet → back to the scorecard (R-10). */
function SectionGate({ section }: { section: Section }) {
  const me = useMe()
  if (!section.roles.includes(me.role)) return <ForbiddenPage section={section} />
  return <Navigate to="/" replace />
}

/** A built section: its page for the roles that may read it, the no-access page for the others. */
function Allowed({
  section,
  write = false,
  only,
  children,
}: {
  section: Section
  write?: boolean
  /** A narrower rule than the section's own roles (spec 0005: jobs are written by the owner). */
  only?: (role: Role) => boolean
  children: ReactNode
}) {
  const me = useMe()
  if (
    !section.roles.includes(me.role) ||
    (write && !canWriteQuotes(me.role)) ||
    only?.(me.role) === false
  )
    return <ForbiddenPage section={section} />
  return children
}

function section(key: Section['key']): Section {
  const found = sections.find((s) => s.key === key)
  if (!found) throw new Error(`section ${key} missing`)
  return found
}
const quotes = section('teklifler')
const customers = section('musteriler')
const jobs = section('isler')
const expenses = section('giderler')
const targets = section('hedefler')
const settings = section('ayarlar')

export const routes: RouteObject[] = [
  { path: '/giris', element: <LoginPage /> },
  // Spec 0010: one-time links, the key in the fragment.
  { path: '/davet', element: <SetPasswordPage /> },
  { path: '/parola-sifirla', element: <SetPasswordPage /> },
  {
    element: <RequireAuth />,
    children: [
      { index: true, element: <ScorecardPage /> },
      {
        path: '/ayarlar',
        element: (
          <Allowed section={settings}>
            <UsersPage />
          </Allowed>
        ),
      },
      {
        path: '/teklifler',
        element: (
          <Allowed section={quotes}>
            <QuotePipelinePage />
          </Allowed>
        ),
      },
      {
        path: '/teklifler/yeni',
        element: (
          <Allowed section={quotes} write>
            <QuoteFormPage />
          </Allowed>
        ),
      },
      {
        path: '/teklifler/:id/duzenle',
        element: (
          <Allowed section={quotes} write>
            <QuoteFormPage />
          </Allowed>
        ),
      },
      {
        path: '/teklifler/:id/revizyon',
        element: (
          <Allowed section={quotes} write>
            <RevisionPage />
          </Allowed>
        ),
      },
      {
        path: '/musteriler',
        element: (
          <Allowed section={customers}>
            <CustomersPage />
          </Allowed>
        ),
      },
      {
        path: '/isler',
        element: (
          <Allowed section={jobs}>
            <JobsPage />
          </Allowed>
        ),
      },
      {
        path: '/isler/tahsilat',
        element: (
          <Allowed section={jobs}>
            <CollectionsPage />
          </Allowed>
        ),
      },
      {
        path: '/isler/yeni',
        element: (
          <Allowed section={jobs} only={canWriteJobs}>
            <JobFormPage />
          </Allowed>
        ),
      },
      {
        path: '/isler/:id/plan',
        element: (
          <Allowed section={jobs} only={canWriteJobs}>
            <PlanEditPage />
          </Allowed>
        ),
      },
      // Spec 0008: whoever reads the expenses also writes them (Owner, Finance).
      {
        path: '/giderler',
        element: (
          <Allowed section={expenses}>
            <ExpensesPage />
          </Allowed>
        ),
      },
      {
        path: '/giderler/yeni',
        element: (
          <Allowed section={expenses}>
            <ExpenseFormPage key="new" />
          </Allowed>
        ),
      },
      {
        path: '/giderler/:id/duzenle',
        element: (
          <Allowed section={expenses}>
            <ExpenseFormPage key="edit" />
          </Allowed>
        ),
      },
      {
        path: '/hedefler',
        element: (
          <Allowed section={targets}>
            <TargetsPage />
          </Allowed>
        ),
      },
      // Spec 0012: whoever writes a kind of record also imports it.
      {
        path: '/musteriler/ice-aktar',
        element: (
          <Allowed section={customers} write>
            <ImportPage key="customers" kind="customers" />
          </Allowed>
        ),
      },
      {
        path: '/teklifler/ice-aktar',
        element: (
          <Allowed section={quotes} write>
            <ImportPage key="quotes" kind="quotes" />
          </Allowed>
        ),
      },
      {
        path: '/giderler/ice-aktar',
        element: (
          <Allowed section={expenses}>
            <ImportPage key="expenses" kind="expenses" />
          </Allowed>
        ),
      },
      ...sections
        .filter((s) => !s.built)
        .map((s) => ({ path: s.path, element: <SectionGate section={s} /> })),
      { path: '*', element: <Navigate to="/" replace /> },
    ],
  },
]
