import { Navigate, type RouteObject } from 'react-router'
import { useMe } from './auth/AuthProvider'
import { RequireAuth } from './auth/RequireAuth'
import { ForbiddenPage } from './pages/ForbiddenPage'
import { LoginPage } from './pages/LoginPage'
import { ScorecardPage } from './pages/ScorecardPage'
import { sections, type Section } from './sections'

/** Not permitted → S-7; permitted but not built yet → back to the scorecard (R-10). */
function SectionGate({ section }: { section: Section }) {
  const me = useMe()
  if (!section.roles.includes(me.role)) return <ForbiddenPage section={section} />
  return <Navigate to="/" replace />
}

export const routes: RouteObject[] = [
  { path: '/giris', element: <LoginPage /> },
  {
    element: <RequireAuth />,
    children: [
      { index: true, element: <ScorecardPage /> },
      ...sections
        .filter((s) => !s.built)
        .map((section) => ({ path: section.path, element: <SectionGate section={section} /> })),
      { path: '*', element: <Navigate to="/" replace /> },
    ],
  },
]
