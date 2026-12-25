import type { CSSProperties, ReactNode } from 'react'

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
  // An amount never breaks (a minus alone at a line's end hides a loss), so a long one gets a
  // smaller font: styles.css sizes it by the longest part that has to stay on one line.
  const longest = Math.max(...value.split(' ').map((part) => part.length))
  return (
    <div className={emphasis ? 'hero-card hero-card-emphasis' : 'hero-card'}>
      <div className="hero-label">{label}</div>
      <div className="hero-amount">
        <div className="hero-value" style={{ '--chars': longest } as CSSProperties}>
          {value}
        </div>
      </div>
      <div className="hero-detail">{detail}</div>
      {children}
    </div>
  )
}
