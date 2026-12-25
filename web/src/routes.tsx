import type { ReactNode } from 'react'
import { Navigate, type RouteObject } from 'react-router'
import { useMe } from './auth/AuthProvider'
import { RequireAuth } from './auth/RequireAuth'
import { CustomersPage } from './pages/CustomersPage'
import { ForbiddenPage } from './pages/ForbiddenPage'
import { LoginPage } from './pages/LoginPage'
import { QuoteFormPage } from './pages/QuoteFormPage'
import { QuotePipelinePage } from './pages/QuotePipelinePage'
import { RevisionPage } from './pages/RevisionPage'
import { ScorecardPage } from './pages/ScorecardPage'
import { SetPasswordPage } from './pages/SetPasswordPage'
import { UsersPage } from './pages/UsersPage'
import { canWriteQuotes, sections, type Section } from './sections'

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
  children,
}: {
  section: Section
  write?: boolean
  children: ReactNode
}) {
  const me = useMe()
  if (!section.roles.includes(me.role) || (write && !canWriteQuotes(me.role)))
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
      ...sections
        .filter((s) => !s.built)
        .map((s) => ({ path: s.path, element: <SectionGate section={s} /> })),
      { path: '*', element: <Navigate to="/" replace /> },
    ],
  },
]
