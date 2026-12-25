import type { WinRate } from '../api/types'
import { strings } from '../strings.tr'

const t = strings.winRate

/** S-1, S-2 (spec 0004, R-1, R-2): the server counts and rounds; nothing is computed here. */
export function WinRatePanel({ rate }: { rate: WinRate }) {
  return (
    <div className="win-rate">
      <section className="hero-card win-rate-figure" aria-labelledby="win-rate-title">
        <h2 id="win-rate-title" className="hero-label">
          {t.title}
        </h2>
        <div className="win-rate-value">
          <span className="hero-value">
            {rate.percent === null ? '—' : t.percent(rate.percent)}
          </span>
          <span className="strong">{t.fraction(rate.won, rate.decided)}</span>
        </div>
        <p className="hero-detail">{rate.decided === 0 ? t.nothingDecided : t.explanation}</p>
      </section>
      <section className="hero-card win-rate-reasons" aria-labelledby="loss-reasons-title">
        <h2 id="loss-reasons-title" className="hero-label">
          {t.reasonsTitle}
        </h2>
        {rate.lost === 0 ? (
          <p className="win-rate-none">{t.noneLost}</p>
        ) : (
          <dl className="reason-counts">
            {rate.lossReasons.map((r) => (
              <div key={r.reason}>
                <dt>{strings.quotes.lossReasons[r.reason]}</dt>
                <dd>{r.count}</dd>
              </div>
            ))}
          </dl>
        )}
        <p className="hero-detail">
          {rate.lost === 0 ? t.reasonsHint : t.lostCount(rate.lost)}
          {rate.abandoned > 0 && ` ${t.abandonedCount(rate.abandoned)}`}
        </p>
      </section>
    </div>
  )
}
