import { render } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter } from 'react-router'
import { App, createQueryClient } from '../App'
import type { Role } from '../api/types'
import { routes } from '../routes'
import { backend, emailFor, people } from './handlers'

/** The whole app at `path`, in memory, against the MSW backend. */
export function renderApp(path = '/') {
  const router = createMemoryRouter(routes, { initialEntries: [path] })
  const user = userEvent.setup()
  const queryClient = createQueryClient()
  const view = render(<App router={router} queryClient={queryClient} />)
  return { ...view, router, user, queryClient }
}

/** As if the browser still held a refresh cookie for `role` from an earlier visit. */
export function signedInAs(role: Role) {
  backend.cookie = true
  backend.signedIn = people[emailFor(role)] ?? null
}
