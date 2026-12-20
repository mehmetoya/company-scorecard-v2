import { useState, type ReactNode } from 'react'
import { useNavigate } from 'react-router'
import { useAuth, useMe } from '../auth/AuthProvider'
import { initials } from '../lib/format'
import { strings } from '../strings.tr'
import { Brand } from './Brand'
import { Sidebar } from './Sidebar'

export function AppShell({ title, children }: { title: string; children: ReactNode }) {
  const me = useMe()
  const { signOut } = useAuth()
  const navigate = useNavigate()
  const [menuOpen, setMenuOpen] = useState(false)

  const onLogout = async () => {
    await signOut()
    navigate('/giris', { replace: true })
  }

  return (
    <div className="shell" onKeyDown={(e) => e.key === 'Escape' && setMenuOpen(false)}>
      <Sidebar
        role={me.role}
        organizationName={me.organizationName}
        open={menuOpen}
        onNavigate={() => setMenuOpen(false)}
      />
      {menuOpen && (
        <button
          type="button"
          className="scrim"
          aria-label={strings.shell.closeMenu}
          onClick={() => setMenuOpen(false)}
        />
      )}
      <div className="shell-main">
        <header className="topbar">
          <span className="topbar-brand">
            <Brand />
          </span>
          <div className="topbar-title">{title}</div>
          <div className="topbar-user">
            <span className="user-name">
              {me.displayName} ({strings.roles[me.role]})
            </span>
            <span className="avatar" aria-hidden="true">
              {initials(me.displayName)}
            </span>
            <button type="button" className="button-secondary" onClick={() => void onLogout()}>
              {strings.shell.logout}
            </button>
            <button
              type="button"
              className="menu-toggle"
              aria-label={menuOpen ? strings.shell.closeMenu : strings.shell.openMenu}
              aria-expanded={menuOpen}
              aria-controls="main-menu"
              onClick={() => setMenuOpen((v) => !v)}
            >
              <svg
                aria-hidden="true"
                width="20"
                height="20"
                viewBox="0 0 20 20"
                fill="none"
                stroke="currentColor"
                strokeWidth="1.8"
              >
                <path d="M3 6h14" />
                <path d="M3 10h14" />
                <path d="M3 14h14" />
              </svg>
            </button>
          </div>
        </header>
        <main className="content">{children}</main>
      </div>
    </div>
  )
}
