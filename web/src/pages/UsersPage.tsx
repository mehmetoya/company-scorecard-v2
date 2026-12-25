import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState, type FormEvent, type RefObject } from 'react'
import { ApiError } from '../api/client'
import { shownData } from '../api/shownData'
import type { Role, UserAccount, UserLink, UserStatus } from '../api/types'
import {
  createPasswordLink,
  getUserApprovalLinks,
  getUsers,
  inviteUser,
  renewInvitation,
  reopenUser,
  userKeys,
} from '../api/users'
import { useAuth, useMe } from '../auth/AuthProvider'
import { AppShell } from '../components/AppShell'
import { CancelInvitationDialog } from '../components/CancelInvitationDialog'
import { ChangeRoleDialog } from '../components/ChangeRoleDialog'
import { CloseUserDialog } from '../components/CloseUserDialog'
import { LinkDialog } from '../components/LinkDialog'
import { LoadFailed } from '../components/LoadFailed'
import { StaleNotice } from '../components/StaleNotice'
import { UserApprovalLinks } from '../components/UserApprovalLinks'
import { useKeptFocus } from '../components/useKeptFocus'
import { formatInstantDate } from '../lib/format'
import { strings } from '../strings.tr'

const t = strings.users
const roles = Object.keys(strings.roles) as Role[]
const statuses = Object.keys(t.statuses) as UserStatus[]

type Field = 'displayName' | 'email' | 'role'
type Errors = Partial<Record<Field, string>>

function check(values: Record<Field, string>): Errors {
  const errors: Errors = {}
  const name = values.displayName.trim()
  if (!name) errors.displayName = t.form.nameRequired
  else if (name.length > 200) errors.displayName = t.form.nameTooLong
  const email = values.email.trim()
  if (!email) errors.email = t.form.emailRequired
  else if (!/^[^\s@]+@[^\s@]+$/.test(email)) errors.email = t.form.emailInvalid
  if (!values.role) errors.role = t.form.roleRequired
  return errors
}

/** S-2 (spec 0010, R-2). */
function InviteForm({
  onInvited,
  onCancel,
}: {
  onInvited: (link: UserLink) => void
  onCancel: () => void
}) {
  const first = useRef<HTMLInputElement>(null)
  const [values, setValues] = useState<Record<Field, string>>({
    displayName: '',
    email: '',
    role: '',
  })
  const [errors, setErrors] = useState<Errors>({})
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    first.current?.focus()
  }, [])

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    const found = check(values)
    setErrors(found)
    setFailure(null)
    if (Object.keys(found).length > 0) return
    setBusy(true)
    try {
      onInvited(
        await inviteUser({
          displayName: values.displayName.trim(),
          email: values.email.trim(),
          role: values.role as Role,
        }),
      )
    } catch (error) {
      if (error instanceof ApiError && error.code === 'email_unavailable') {
        setErrors({ email: t.form.emailUnavailable })
      } else if (error instanceof ApiError && Object.keys(error.fields).length > 0) {
        setErrors({
          displayName: error.fields.displayName?.[0],
          email: error.fields.email?.[0],
          role: error.fields.role?.[0],
        })
      } else {
        setFailure((error instanceof ApiError && error.detail) || t.failed)
      }
      setBusy(false)
    }
  }

  const describe = (field: Field) => (errors[field] ? `invite-${field}-error` : undefined)
  const message = (field: Field) =>
    errors[field] && (
      <span id={`invite-${field}-error`} className="field-error">
        {errors[field]}
      </span>
    )
  const role = values.role as Role | ''

  return (
    <form
      className="panel pipeline-side"
      noValidate
      onSubmit={(e) => void submit(e)}
      aria-labelledby="invite-heading"
    >
      <h2 id="invite-heading" className="form-heading">
        {t.form.title}
      </h2>
      {failure && (
        <div role="alert" className="alert alert-error">
          {failure}
        </div>
      )}
      <div className="field">
        <label htmlFor="invite-displayName">{t.form.displayName}</label>
        <input
          id="invite-displayName"
          ref={first}
          autoComplete="off"
          value={values.displayName}
          onChange={(e) => setValues({ ...values, displayName: e.target.value })}
          aria-invalid={errors.displayName ? true : undefined}
          aria-describedby={describe('displayName')}
        />
        {message('displayName')}
      </div>
      <div className="field">
        <label htmlFor="invite-email">{t.form.email}</label>
        <input
          id="invite-email"
          type="email"
          autoComplete="off"
          value={values.email}
          onChange={(e) => setValues({ ...values, email: e.target.value })}
          aria-invalid={errors.email ? true : undefined}
          aria-describedby={describe('email')}
        />
        {message('email')}
      </div>
      <div className="field">
        <label htmlFor="invite-role">{t.form.role}</label>
        <select
          id="invite-role"
          value={role}
          onChange={(e) => setValues({ ...values, role: e.target.value })}
          aria-invalid={errors.role ? true : undefined}
          aria-describedby={describe('role') ?? (role ? 'invite-role-hint' : undefined)}
        >
          <option value="">{t.form.rolePlaceholder}</option>
          {roles.map((r) => (
            <option key={r} value={r}>
              {strings.roles[r]}
            </option>
          ))}
        </select>
        {message('role')}
        {role && (
          <span id="invite-role-hint" className="small muted">
            {t.form.roleHints[role]}
          </span>
        )}
      </div>
      <div className="actions">
        <button type="submit" className="button-primary" aria-disabled={busy ? true : undefined}>
          {t.form.submit}
        </button>
        <button type="button" className="button-secondary button-tall" onClick={onCancel}>
          {t.cancel}
        </button>
      </div>
    </form>
  )
}

function UserStatusBadge({ user }: { user: UserAccount }) {
  return (
    <span className={`status user-${user.status.toLowerCase()}`}>{t.statuses[user.status]}</span>
  )
}

function linkNote(user: UserAccount): string | null {
  if (user.status !== 'Invited') return null
  if (!user.linkExpiresAt) return t.noLink
  return user.linkExpired ? t.linkExpired : t.linkUntil(formatInstantDate(user.linkExpiresAt))
}

function UserTable({
  users,
  selectedId,
  onSelect,
}: {
  users: UserAccount[]
  selectedId: string | null
  onSelect: (id: string) => void
}) {
  return (
    <div className="table-box">
      <table className="quote-table user-table">
        <caption>{t.title}</caption>
        <thead>
          <tr>
            <th scope="col">{t.colUser}</th>
            <th scope="col">{t.colEmail}</th>
            <th scope="col">{t.colRole}</th>
            <th scope="col">{t.colStatus}</th>
          </tr>
        </thead>
        <tbody>
          {users.map((user) => {
            const note = linkNote(user)
            return (
              <tr key={user.id} className={user.id === selectedId ? 'row-selected' : undefined}>
                <th scope="row" className="row-head">
                  <button
                    type="button"
                    className="row-title"
                    aria-pressed={user.id === selectedId}
                    onClick={() => onSelect(user.id)}
                  >
                    {user.displayName}
                  </button>
                </th>
                <td className="cell-email">{user.email}</td>
                <td>{strings.roles[user.role]}</td>
                <td>
                  <UserStatusBadge user={user} />
                  {note && <div className="row-sub">{note}</div>}
                </td>
              </tr>
            )
          })}
        </tbody>
      </table>
    </div>
  )
}

/** The selected user and what the Owner may do with them in this state (spec 0010, R-4, R-5). */
function UserPanel({
  user,
  heading,
  onChanged,
  onCancelled,
}: {
  user: UserAccount
  heading: RefObject<HTMLHeadingElement | null>
  onChanged: (changed: UserAccount, message: string | null) => Promise<void>
  onCancelled: (user: UserAccount) => void
}) {
  const queryClient = useQueryClient()
  const roleButton = useRef<HTMLButtonElement>(null)
  const closeButton = useRef<HTMLButtonElement>(null)
  const linkButton = useRef<HTMLButtonElement>(null)
  const cancelButton = useRef<HTMLButtonElement>(null)
  const [dialog, setDialog] = useState<'role' | 'close' | 'cancel' | null>(null)
  const [link, setLink] = useState<UserLink | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const approvalLinks = useQuery({
    queryKey: userKeys.approvalLinks(user.id),
    queryFn: () => getUserApprovalLinks(user.id),
    staleTime: 0,
  })
  useKeptFocus(heading)
  const linkCount = shownData(approvalLinks)?.length ?? 0

  // The list may have been read again meanwhile, and the button gone with the user's old state.
  const giveFocusTo = (button: RefObject<HTMLButtonElement | null>) =>
    (button.current ?? heading.current)?.focus()

  const run = async (action: () => Promise<void>) => {
    if (busy) return
    setBusy(true)
    setFailure(null)
    try {
      await action()
    } catch (error) {
      setFailure((error instanceof ApiError && error.detail) || t.failed)
      // Refused for the user's state: the panel was out of date, so read it again.
      if (error instanceof ApiError && error.status === 409)
        void queryClient.invalidateQueries({ queryKey: userKeys.all })
    } finally {
      setBusy(false)
    }
  }

  const createLink = () =>
    run(async () => {
      const made = await (user.status === 'Invited' ? renewInvitation : createPasswordLink)(user.id)
      setLink(made)
      await onChanged(made.user, null)
    })

  const reopen = () =>
    run(async () => {
      const changed = await reopenUser(user.id)
      // Its button is gone once the user is open: the heading keeps the place.
      heading.current?.focus()
      await onChanged(changed, t.reopened(changed.displayName))
    })

  return (
    <section className="panel pipeline-side" aria-labelledby="user-heading">
      <h2 id="user-heading" ref={heading} tabIndex={-1} className="chain-title">
        {user.displayName}
      </h2>
      <p className="chain-sub">{user.email}</p>
      <dl className="facts">
        <div>
          <dt>{t.colRole}</dt>
          <dd>{strings.roles[user.role]}</dd>
        </div>
        <div>
          <dt>{t.colStatus}</dt>
          <dd>
            <UserStatusBadge user={user} />
          </dd>
        </div>
      </dl>
      {failure && (
        <div role="alert" className="alert alert-error">
          {failure}
        </div>
      )}
      <div className="actions">
        {user.status === 'Closed' ? (
          <button
            // Without a key React turns this very button, focus included, into "Rolü değiştir".
            key="reopen"
            type="button"
            className="button-secondary button-tall"
            aria-disabled={busy ? true : undefined}
            onClick={() => void reopen()}
          >
            {t.reopen}
          </button>
        ) : (
          <>
            <button
              ref={roleButton}
              type="button"
              className="button-secondary button-tall"
              onClick={() => setDialog('role')}
            >
              {t.changeRole}
            </button>
            <button
              ref={linkButton}
              type="button"
              className="button-secondary button-tall"
              aria-disabled={busy ? true : undefined}
              onClick={() => void createLink()}
            >
              {user.status === 'Invited' ? t.renewInvitation : t.passwordLink}
            </button>
            {user.status === 'Invited' && (
              <button
                ref={cancelButton}
                type="button"
                className="button-secondary button-tall"
                onClick={() => setDialog('cancel')}
              >
                {t.cancelInvitation}
              </button>
            )}
            <button
              ref={closeButton}
              type="button"
              className="button-secondary button-tall"
              aria-label={t.closeLabel(user.displayName)}
              onClick={() => setDialog('close')}
            >
              {t.close}
            </button>
          </>
        )}
      </div>
      <UserApprovalLinks userId={user.id} query={approvalLinks} />
      <p className="chain-foot">{t.sessionNote}</p>
      {dialog === 'role' && (
        <ChangeRoleDialog
          user={user}
          linkCount={linkCount}
          onClose={() => {
            setDialog(null)
            giveFocusTo(roleButton)
          }}
          onChanged={(changed) => {
            setDialog(null)
            giveFocusTo(roleButton)
            const text = t.roleChanged(changed.displayName, strings.roles[changed.role])
            void onChanged(changed, changed.role === user.role ? null : text)
          }}
        />
      )}
      {dialog === 'cancel' && (
        <CancelInvitationDialog
          user={user}
          onClose={() => {
            setDialog(null)
            giveFocusTo(cancelButton)
          }}
          onCancelled={onCancelled}
        />
      )}
      {dialog === 'close' && (
        <CloseUserDialog
          user={user}
          linkCount={linkCount}
          onClose={() => {
            setDialog(null)
            giveFocusTo(closeButton)
          }}
          onChanged={(changed) => {
            setDialog(null)
            heading.current?.focus()
            void onChanged(changed, t.closed(changed.displayName))
          }}
        />
      )}
      {link && (
        <LinkDialog
          link={link}
          onClose={() => {
            setLink(null)
            linkButton.current?.focus()
          }}
        />
      )}
    </section>
  )
}

/** Ayarlar → Kullanıcılar, S-1 (spec 0010, R-1): the Owner only. */
export function UsersPage() {
  const me = useMe()
  const { signOut } = useAuth()
  const queryClient = useQueryClient()
  const query = useQuery({ queryKey: userKeys.all, queryFn: getUsers })
  const inviteButton = useRef<HTMLButtonElement>(null)
  const heading = useRef<HTMLHeadingElement>(null)
  const [status, setStatus] = useState<UserStatus | ''>('')
  const [search, setSearch] = useState('')
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [inviting, setInviting] = useState(false)
  const [invited, setInvited] = useState<UserLink | null>(null)
  const [message, setMessage] = useState('')

  const onChanged = async (changed: UserAccount, text: string | null) => {
    // The Owner's own role or account changed: the server ended this session too (R-16).
    if (changed.id === me.userId && (changed.role !== me.role || changed.status === 'Closed')) {
      await signOut()
      return
    }
    setMessage(text ?? '')
    queryClient.setQueryData<UserAccount[]>(userKeys.all, (users) =>
      users?.map((u) => (u.id === changed.id ? changed : u)),
    )
    await queryClient.invalidateQueries({ queryKey: userKeys.all })
  }

  const onCancelled = (user: UserAccount) => {
    // The user is gone, and the panel with them: the page's own button keeps the focus.
    inviteButton.current?.focus()
    setSelectedId(null)
    setMessage(t.invitationCancelled(user.displayName))
    queryClient.setQueryData<UserAccount[]>(userKeys.all, (users) =>
      users?.filter((u) => u.id !== user.id),
    )
    void queryClient.invalidateQueries({ queryKey: userKeys.all })
  }

  const data = shownData(query)
  let body
  if (query.isPending) {
    body = (
      <p role="status" className="small muted">
        {t.loading}
      </p>
    )
    // A failed refetch keeps the list and an open dialog; a refusal takes them away.
  } else if (!data) {
    body = (
      <LoadFailed title={t.loadFailed} error={query.error} onRetry={() => void query.refetch()} />
    )
  } else {
    const text = search.trim()
    const shown = data.filter(
      (u) =>
        (!status || u.status === status) &&
        (u.displayName.toLocaleLowerCase('tr-TR').includes(text.toLocaleLowerCase('tr-TR')) ||
          u.email.toLowerCase().includes(text.toLowerCase())),
    )
    const selected = data.find((u) => u.id === selectedId)
    body = (
      <>
        <div className="toolbar">
          <div className="filters">
            <div className="field">
              <label htmlFor="user-status">{t.filterStatus}</label>
              <select
                id="user-status"
                value={status}
                onChange={(e) => setStatus(e.target.value as UserStatus | '')}
              >
                <option value="">{t.filterAll}</option>
                {statuses.map((s) => (
                  <option key={s} value={s}>
                    {t.statuses[s]}
                  </option>
                ))}
              </select>
            </div>
            <div className="field">
              <label htmlFor="user-search">{t.search}</label>
              <input
                id="user-search"
                type="search"
                placeholder={t.searchPlaceholder}
                value={search}
                onChange={(e) => setSearch(e.target.value)}
              />
            </div>
          </div>
          <button
            ref={inviteButton}
            type="button"
            className="button-primary"
            onClick={() => {
              setMessage('')
              setInviting(true)
            }}
          >
            {t.invite}
          </button>
        </div>
        <div className="pipeline">
          <div className="pipeline-list">
            {shown.length === 0 ? (
              <p className="panel panel-text">{t.noMatch}</p>
            ) : (
              <UserTable
                users={shown}
                selectedId={inviting ? null : selectedId}
                onSelect={(id) => {
                  setMessage('')
                  setInviting(false)
                  setSelectedId(id)
                }}
              />
            )}
          </div>
          {inviting ? (
            <InviteForm
              onCancel={() => {
                setInviting(false)
                inviteButton.current?.focus()
              }}
              onInvited={(link) => {
                setInviting(false)
                setSelectedId(null)
                setInvited(link)
                void queryClient.invalidateQueries({ queryKey: userKeys.all })
              }}
            />
          ) : selected ? (
            <UserPanel
              key={selected.id}
              user={selected}
              heading={heading}
              onChanged={onChanged}
              onCancelled={onCancelled}
            />
          ) : (
            <section className="panel pipeline-side">
              <p className="panel-text">{t.selectHint}</p>
            </section>
          )}
        </div>
      </>
    )
  }

  const count = (s: UserStatus) => data?.filter((u) => u.status === s).length ?? 0
  return (
    <AppShell title={strings.sections.ayarlar}>
      <div className="page-head">
        <h1 className="page-title">
          {data ? t.headSummary(count('Active'), count('Invited'), count('Closed')) : t.title}
        </h1>
        <p className="small muted">{t.note}</p>
      </div>
      <p role="status" className="visually-hidden">
        {message}
      </p>
      <StaleNotice query={query} what="list" />
      {body}
      {invited && (
        <LinkDialog
          link={invited}
          onClose={() => {
            setInvited(null)
            inviteButton.current?.focus()
          }}
        />
      )}
    </AppShell>
  )
}
