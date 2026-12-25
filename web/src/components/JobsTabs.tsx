import { NavLink } from 'react-router'
import { strings } from '../strings.tr'

const t = strings.collections

/** Spec 0006: the two views of the section, jobs and collections. */
export function JobsTabs() {
  return (
    <nav aria-label={t.tabsLabel} className="tabs">
      <NavLink to="/isler" end className="tab">
        {t.tabJobs}
      </NavLink>
      <NavLink to="/isler/tahsilat" end className="tab">
        {t.tabCollections}
      </NavLink>
    </nav>
  )
}
