import { QueryCache, QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { RouterProvider, createBrowserRouter, type createMemoryRouter } from 'react-router'
import { isRefusal } from './api/shownData'
import { AuthProvider } from './auth/AuthProvider'
import { routes } from './routes'

type AppRouter = ReturnType<typeof createBrowserRouter> | ReturnType<typeof createMemoryRouter>

export function createQueryClient(): QueryClient {
  return new QueryClient({
    // What the server refused is not kept either: a 5xx on the next read would show it again (B-36).
    queryCache: new QueryCache({
      onError: (error, query) => {
        if (isRefusal(error)) query.setState({ ...query.state, data: undefined })
      },
    }),
    defaultOptions: { queries: { retry: false, refetchOnWindowFocus: false } },
  })
}

export function App({ router, queryClient }: { router?: AppRouter; queryClient?: QueryClient }) {
  return (
    <QueryClientProvider client={queryClient ?? defaultQueryClient}>
      <AuthProvider>
        <RouterProvider router={router ?? defaultRouter()} />
      </AuthProvider>
    </QueryClientProvider>
  )
}

const defaultQueryClient = createQueryClient()
let browserRouter: ReturnType<typeof createBrowserRouter> | undefined
const defaultRouter = () => (browserRouter ??= createBrowserRouter(routes))
