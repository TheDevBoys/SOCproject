import Badge from '../../../../src/components/ui/Badge'
import Button from '../../../../src/components/ui/Button'
import { roleLabel } from '../../../../src/types/roleLabels'
import type { User } from '../../../../src/types/user'
import type { UserActionMenu } from './UserActionsMenu'
import Card from '../../../../src/components/ui/Card'
import Message from '../../../../src/components/ui/Message'
import Table from '../../../../src/components/ui/Table'
import textStyles from '../../../../src/components/ui/Text.module.css'
import styles from '../page.module.css'

function formatLastSignIn(lastSignIn: string | null): string {
  if (!lastSignIn) {
    return 'Never signed in'
  }

  return new Date(lastSignIn).toLocaleString()
}

type UsersTableProps = {
  users: User[]
  loading: boolean
  error: string | null
  currentUserId?: string
  canResetMfa: boolean
  canUpdateUsers: boolean
  canDeleteUsers: boolean
  canInviteUsers: boolean
  canManageAccess: boolean
  inviteSuccess: string | null
  accessError: string
  onInvite: () => void
  onOpenActions: (menu: UserActionMenu) => void
}

export default function UsersTable({
  users,
  loading,
  error,
  currentUserId,
  canResetMfa,
  canUpdateUsers,
  canDeleteUsers,
  canInviteUsers,
  canManageAccess,
  inviteSuccess,
  accessError,
  onInvite,
  onOpenActions,
}: UsersTableProps) {
  return (
    <Card
      title="Users"
      titleId="users-heading"
      badge={(
        <Badge count aria-hidden={loading || Boolean(error) || undefined}>
          {!loading && !error && users.length}
        </Badge>
      )}
      actions={canInviteUsers && <Button onClick={onInvite}>Invite user</Button>}
      flush
    >
      <Message tone="success" layout="inset">{inviteSuccess}</Message>
      <Message layout="inset">{accessError}</Message>

      {/* USERS TABLE */}

      {error ? (
        <Message layout="inset">{error}</Message>
      ) : (
        <Table minWidth={750} className={styles.usersTable}>
          <thead>
            <tr>
              <th>Name</th>
              <th>Email</th>
              <th>Role</th>
              <th>Customer access</th>
              <th>2FA</th>
              <th>Last sign-in</th>
              <th>Status</th>
              <th>Actions</th>
            </tr>
          </thead>

          <tbody>
            {loading && (
              <tr role="row">
                <td role="cell" colSpan={8} className={textStyles.muted}>
                  <span role="status">Loading users…</span>
                </td>
              </tr>
            )}
            {!loading && users.map(user => {
              // role.manage is reserved for Superusers.
              const protectedUser = user.role === 'Superuser'
              const canEdit = canUpdateUsers && (!protectedUser || currentUserId === user.id)
              const canEditAccess = canManageAccess && !protectedUser
              const canChangeStatus = canUpdateUsers &&
                currentUserId !== user.id && user.status !== 'Invited' &&
                !protectedUser
              const canDelete = canDeleteUsers && !protectedUser && currentUserId !== user.id
              const canResetMfaForUser = canResetMfa && currentUserId !== undefined && currentUserId !== user.id && user.status !== 'Invited'

              return (
                <tr role="row" key={user.id}>
                  <td role="cell" data-label="Name" className={styles.userName}>
                    {user.name}
                  </td>

                  <td role="cell" data-label="Email">{user.email}</td>
                  <td role="cell" data-label="Role">{roleLabel(user.role, user.roleName)}</td>

                  <td role="cell" data-label="Customer access">
                    {user.customerAccess}
                  </td>

                  <td role="cell" data-label="2FA">
                    <Badge tone={user.twoFactor ? 'green' : 'yellow'}>
                      {user.twoFactor
                        ? 'Active'
                        : 'Not set up'}
                    </Badge>
                  </td>

                  <td role="cell" data-label="Last sign-in" className={textStyles.muted}>
                    {formatLastSignIn(user.lastSignIn)}
                  </td>

                  <td role="cell" data-label="Status">{user.status}</td>
                  <td role="cell" data-label="Actions">
                    {(canEdit || canEditAccess || canChangeStatus || canDelete || canResetMfaForUser) && (
                      <Button variant="secondary" size="small"
                        aria-label={`Actions for ${user.name}`} aria-haspopup="dialog"
                        onClick={() => onOpenActions({ user, canEdit, canEditAccess, canChangeStatus, canDelete, canResetMfa: canResetMfaForUser })}>
                        ⋯
                      </Button>
                    )}
                  </td>
                </tr>
              )
            })}
          </tbody>
        </Table>
      )}
    </Card>
  )
}
