import type { ReactNode } from 'react'

export function HeroCard({
  label,
  value,
  detail,
  emphasis = false,
  children,
}: {
  label: string
  value: string
  detail: string
  emphasis?: boolean
  children?: ReactNode
}) {
  return (
    <div className={emphasis ? 'hero-card hero-card-emphasis' : 'hero-card'}>
      <div className="hero-label">{label}</div>
      <div className="hero-value">{value}</div>
      <div className="hero-detail">{detail}</div>
      {children}
    </div>
  )
}
