import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { RouterProvider, createBrowserRouter, type createMemoryRouter } from 'react-router'
import { AuthProvider } from './auth/AuthProvider'
import { routes } from './routes'

type AppRouter = ReturnType<typeof createBrowserRouter> | ReturnType<typeof createMemoryRouter>

export function createQueryClient(): QueryClient {
  return new QueryClient({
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
