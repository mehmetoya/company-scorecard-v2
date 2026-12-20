import { Link } from 'react-router'
import { useMe } from '../auth/AuthProvider'
import { AppShell } from '../components/AppShell'
import type { Section } from '../sections'
import { strings } from '../strings.tr'

export function ForbiddenPage({ section }: { section: Section }) {
  const me = useMe()
  const role = strings.roles[me.role]
  return (
    <AppShell title={strings.sections[section.key]}>
      <div className="panel panel-center">
        <svg
          aria-hidden="true"
          width="40"
          height="40"
          viewBox="0 0 40 40"
          fill="none"
          stroke="#475569"
          strokeWidth="2"
        >
          <rect x="10" y="18" width="20" height="15" rx="2" />
          <path d="M14 18v-4a6 6 0 0 1 12 0v4" />
        </svg>
        <h1 className="panel-title">{strings.forbidden.title}</h1>
        <p className="panel-body">
          {me.role === 'Viewer' ? strings.forbidden.viewerBody(role) : strings.forbidden.body(role)}
        </p>
        <Link to="/" className="button-primary">
          {strings.forbidden.back}
        </Link>
      </div>
    </AppShell>
  )
}
