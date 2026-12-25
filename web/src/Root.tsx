import { lazy, Suspense } from 'react'
import { PUBLIC_QUOTE_PATH } from './public/publicApi'

const App = lazy(() => import('./App').then((module) => ({ default: module.App })))
const PublicQuoteApp = lazy(() =>
  import('./public/PublicQuoteApp').then((module) => ({ default: module.PublicQuoteApp })),
)

/**
 * Two applications in one bundle (spec 0009): a customer with a link never loads the internal one,
 * whose first act would be to look for a session.
 */
export function Root({ pathname = window.location.pathname }: { pathname?: string }) {
  const isPublic = pathname.replace(/\/+$/, '') === PUBLIC_QUOTE_PATH
  return <Suspense fallback={null}>{isPublic ? <PublicQuoteApp /> : <App />}</Suspense>
}
