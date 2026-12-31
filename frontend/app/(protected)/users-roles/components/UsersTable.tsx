import Button from '../../../../src/components/ui/Button'
import { roleLabel } from '../../../../src/types/roleLabels'
import type { User } from '../../../../src/types/user'
import type { UserActionMenu } from './UserActionsMenu'
import styles from '../page.module.css'
import cardStyles from '../../../../src/components/ui/CardTable.module.css'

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
    <section
      className={styles.card}
      aria-labelledby="users-heading"
    >
      <div className={styles.cardHeader}>
        <div className={styles.cardTitle}>
          <h2 id="users-heading">Users</h2>

          <span className={styles.countBadge} aria-hidden={loading || Boolean(error) || undefined}>
            {!loading && !error && users.length}
          </span>
        </div>

        {canInviteUsers && (
          <Button
            type="button"
            onClick={onInvite}
          >
            Invite user
          </Button>
        )}
      </div>

      {/* SUCCESS MESSAGE */}

      {inviteSuccess && (
        <p
          role="status"
          className={styles.inviteSuccess}
        >
          {inviteSuccess}
        </p>
      )}

      {accessError && <p role="alert">{accessError}</p>}

      {/* USERS TABLE */}

      {error ? (
        <p role="alert">{error}</p>
      ) : (
        <div className={styles.tableWrapper}>
          <table className={`${styles.table} ${cardStyles.cards}`} role="table">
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
                  <td role="cell" colSpan={8} className={styles.muted}>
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
                      <span
                        className={
                          user.twoFactor
                            ? styles.activeBadge
                            : styles.warningBadge
                        }
                      >
                        {user.twoFactor
                          ? 'Active'
                          : 'Not set up'}
                      </span>
                    </td>

                    <td role="cell" data-label="Last sign-in" className={styles.muted}>
                      {formatLastSignIn(user.lastSignIn)}
                    </td>

                    <td role="cell" data-label="Status">{user.status}</td>
                    <td role="cell" data-label="Actions">
                      {(canEdit || canEditAccess || canChangeStatus || canDelete || canResetMfaForUser) && (
                        <button type="button" className={styles.userActions}
                          aria-label={`Actions for ${user.name}`} aria-haspopup="dialog"
                          onClick={() => onOpenActions({ user, canEdit, canEditAccess, canChangeStatus, canDelete, canResetMfa: canResetMfaForUser })}>
                          ⋯
                        </button>
                      )}
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
