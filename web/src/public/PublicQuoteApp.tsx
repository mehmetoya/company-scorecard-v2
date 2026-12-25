import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { PublicQuotePage } from './PublicQuotePage'

const readKey = () => window.location.hash.slice(1)

/**
 * The customer's side of the product (spec 0009): no router, no session, nothing internal. Opening
 * another link in the same tab changes only the fragment and loads no page, so it is listened for.
 */
export function PublicQuoteApp() {
  // Reading the quote is an event the company sees: only a visit or a click reads it again.
  const [queryClient] = useState(
    () =>
      new QueryClient({
        defaultOptions: {
          queries: {
            retry: false,
            staleTime: Infinity,
            refetchOnWindowFocus: false,
            refetchOnReconnect: false,
          },
        },
      }),
  )
  const [visit, setVisit] = useState(() => ({ number: 1, linkKey: readKey() }))

  useEffect(() => {
    const onHashChange = () => {
      setVisit((previous) => ({ number: previous.number + 1, linkKey: readKey() }))
    }
    window.addEventListener('hashchange', onHashChange)
    return () => {
      window.removeEventListener('hashchange', onHashChange)
    }
  }, [])

  return (
    <QueryClientProvider client={queryClient}>
      <PublicQuotePage key={visit.number} visit={visit.number} linkKey={visit.linkKey} />
    </QueryClientProvider>
  )
}
