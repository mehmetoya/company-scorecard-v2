import type { Role } from './api/types'
import { strings } from './strings.tr'

export type SectionKey = keyof typeof strings.sections

export interface Section {
  key: SectionKey
  path: string
  roles: readonly Role[]
  /** Built in this release; the others show as "yakında" and redirect to the scorecard. */
  built: boolean
}

const everyone: readonly Role[] = ['Owner', 'Sales', 'Finance', 'Viewer']

// docs/security.md, RBAC matrix (v1): a section is visible to the roles that may read any of it.
export const sections: readonly Section[] = [
  { key: 'karne', path: '/', roles: everyone, built: true },
  { key: 'teklifler', path: '/teklifler', roles: ['Owner', 'Sales', 'Finance'], built: true },
  { key: 'musteriler', path: '/musteriler', roles: ['Owner', 'Sales', 'Finance'], built: true },
  { key: 'isler', path: '/isler', roles: ['Owner', 'Sales', 'Finance'], built: true },
  { key: 'giderler', path: '/giderler', roles: ['Owner', 'Finance'], built: false },
  { key: 'hedefler', path: '/hedefler', roles: ['Owner'], built: false },
  { key: 'ayarlar', path: '/ayarlar', roles: ['Owner'], built: false },
]

/** Spec 0003, R-7: who may change quotes and customers (Finance reads only). */
export function canWriteQuotes(role: Role): boolean {
  return role === 'Owner' || role === 'Sales'
}

/** Spec 0004, R-4: only the Owner hands a quote over. */
export function canAssignQuotes(role: Role): boolean {
  return role === 'Owner'
}

/** Spec 0005, R-8: only the owner opens jobs and changes plans; Sales and Finance read. */
export function canWriteJobs(role: Role): boolean {
  return role === 'Owner'
}

/** Spec 0006, R-1: who marks a line collected and undoes it (Sales reads only). */
export function canCollect(role: Role): boolean {
  return role === 'Owner' || role === 'Finance'
}

export function sectionsFor(role: Role): Section[] {
  return sections.filter((s) => s.roles.includes(role))
}
