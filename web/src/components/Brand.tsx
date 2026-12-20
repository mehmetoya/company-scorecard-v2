import { strings } from '../strings.tr'

export function Brand() {
  return (
    <span className="brand">
      {strings.brand.first} <span className="brand-accent">{strings.brand.second}</span>
    </span>
  )
}
