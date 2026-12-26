import { apiGet, apiSend, postAnonymous } from './client'
import type { LinkView, Role, UserAccount, UserApprovalLink, UserLink } from './types'

export const userKeys = {
  all: ['users'] as const,
  approvalLinks: (id: string) => ['users', 'approval-links', id] as const,
}

export const getUsers = () => apiGet<UserAccount[]>('/api/users')

export const getUserApprovalLinks = (id: string) =>
  apiGet<UserApprovalLink[]>(`/api/users/${id}/approval-links`)

export const inviteUser = (input: { displayName: string; email: string; role: Role }) =>
  apiSend<UserLink>('POST', '/api/users', input)

export const renewInvitation = (id: string) =>
  apiSend<UserLink>('POST', `/api/users/${id}/invitation`, {})

export const cancelInvitation = (id: string) =>
  apiSend<UserAccount>('POST', `/api/users/${id}/cancel-invitation`, {})

export const createPasswordLink = (id: string) =>
  apiSend<UserLink>('POST', `/api/users/${id}/password-link`, {})

export const changeUserRole = (id: string, role: Role) =>
  apiSend<UserAccount>('PUT', `/api/users/${id}/role`, { role })

export const closeUser = (id: string) => apiSend<UserAccount>('POST', `/api/users/${id}/close`, {})

export const reopenUser = (id: string) =>
  apiSend<UserAccount>('POST', `/api/users/${id}/reopen`, {})

// Spec 0010, R-7: the key goes in the body only. In the address it sits in the fragment, which the
// browser never sends.
export const openLink = async (key: string) =>
  (await (await postAnonymous('/api/auth/link', { key })).json()) as LinkView

export const setPassword = async (key: string, password: string): Promise<void> => {
  await postAnonymous('/api/auth/password', { key, password })
}
