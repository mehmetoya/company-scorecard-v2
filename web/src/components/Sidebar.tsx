import { NavLink } from 'react-router'
import type { Role } from '../api/types'
import { sectionsFor } from '../sections'
import { strings } from '../strings.tr'
import { Brand } from './Brand'

function GridIcon() {
  return (
    <svg
      aria-hidden="true"
      width="16"
      height="16"
      viewBox="0 0 16 16"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.5"
    >
      <rect x="2" y="2" width="5" height="5" />
      <rect x="9" y="2" width="5" height="5" />
      <rect x="2" y="9" width="5" height="5" />
      <rect x="9" y="9" width="5" height="5" />
    </svg>
  )
}

/** R-9: only the sections the role may read; everything but the scorecard is passive ("yakında"). */
export function Sidebar({
  role,
  organizationName,
  open,
  onNavigate,
}: {
  role: Role
  organizationName: string
  open: boolean
  onNavigate: () => void
}) {
  return (
    <nav
      id="main-menu"
      aria-label={strings.shell.mainMenu}
      className={open ? 'sidebar sidebar-open' : 'sidebar'}
    >
      <div className="sidebar-brand">
        <Brand />
      </div>
      <ul className="sidebar-list">
        {sectionsFor(role).map((section) =>
          section.built ? (
            <li key={section.key}>
              {/* A section stays marked on its sub-pages; every path starts with the scorecard's "/". */}
              <NavLink
                to={section.path}
                end={section.path === '/'}
                className="sidebar-link"
                onClick={onNavigate}
              >
                <GridIcon />
                {strings.sections[section.key]}
              </NavLink>
            </li>
          ) : (
            <li key={section.key}>
              <button type="button" className="sidebar-soon" disabled>
                <span>{strings.sections[section.key]}</span>{' '}
                <span className="badge">{strings.shell.soon}</span>
              </button>
            </li>
          ),
        )}
      </ul>
      <div className="sidebar-foot">
        {strings.version}
        <br />
        {organizationName}
      </div>
    </nav>
  )
}
