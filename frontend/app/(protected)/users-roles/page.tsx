'use client'

import { useState, useEffect } from 'react'

import { useAuth } from '../../../src/hooks/useAuth'
import { usePermission } from '../../../src/hooks/usePermission'

import { getUsers } from '../../../src/services/users'
import { roleRequest } from '../../../src/services/roles'

import type { RoleAccess, RoleCatalog } from '../../../src/types/role'
import type { User } from '../../../src/types/user'

import UsersTable from './components/UsersTable'
import UserActionsMenu, { UserRemovalMenu, type UserAction, type UserActionMenu } from './components/UserActionsMenu'
import UserActionDialog from './components/UserActionDialog'
import ResetMfaDialog from './components/ResetMfaDialog'
import InviteUserDialog from './components/InviteUserDialog'
import RolesTable from './components/RolesTable'
import RolePermissionsDialog from './components/RolePermissionsDialog'
import RoleActionsMenu from './components/RoleActionsMenu'
import DeleteRoleDialog from './components/DeleteRoleDialog'
import RoleEditor from './components/RoleEditor'
import styles from './page.module.css'

export default function UsersRolesPage() {
  const { user: currentUser, refresh: refreshCurrentUser } = useAuth()
  const canReadUsers = usePermission('user.read')
  const canManageRoles = usePermission('role.manage')
  const canInviteUsers = usePermission('user.invite')
  const canUpdateUsers = usePermission('user.update')
  const canDeleteUsers = usePermission('user.delete')
  const canResetMfa = usePermission('user.mfa.reset')

  const [users, setUsers] = useState<User[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [customers, setCustomers] = useState<{ id: number; name: string }[]>([])
  const [catalog, setCatalog] = useState<RoleCatalog | null>(null)
  const [viewedRole, setViewedRole] = useState<RoleAccess | null>(null)
  const [editor, setEditor] = useState<{ mode: 'create' | 'role' | 'user'; initial: RoleAccess; target?: string } | null>(null)
  const [accessError, setAccessError] = useState('')
  const [actionMenu, setActionMenu] = useState<UserActionMenu | null>(null)
  const [removalMenu, setRemovalMenu] = useState<UserActionMenu | null>(null)
  const [userAction, setUserAction] = useState<{ user: User; action: UserAction } | null>(null)
  const [mfaResetUser, setMfaResetUser] = useState<User | null>(null)
  const [roleMenu, setRoleMenu] = useState<RoleAccess | null>(null)
  const [roleToDelete, setRoleToDelete] = useState<RoleAccess | null>(null)
  const [showInviteForm, setShowInviteForm] = useState(false)
  const [inviteSuccess, setInviteSuccess] = useState<string | null>(null)

  async function refreshRoleCounts() {
    if (catalog) setCatalog(await roleRequest<RoleCatalog>())
  }

  async function editUserAccess(user: User) {
    setAccessError('')
    try {
      const initial = await roleRequest<RoleAccess>(`/users/${user.id}`)
      setEditor({ mode: 'user', target: user.id, initial })
    } catch (error) {
      setAccessError(error instanceof Error ? error.message : 'Could not load user access.')
    }
  }

  async function refreshAccess() {
    const [roles, users] = await Promise.all([roleRequest<RoleCatalog>(), getUsers()])
    setCatalog(roles)
    setUsers(users)
    setEditor(null)
    // The change may have touched the signed-in user's own role or permissions.
    await refreshCurrentUser()
  }

  useEffect(() => {
    if (!canReadUsers) return

    let cancelled = false

    async function loadData() {
      setLoading(true)
      try {
        const [usersData, roleCatalog, customersData] = await Promise.all([
          getUsers(),
          canManageRoles ? roleRequest<RoleCatalog>() : null,
          canManageRoles
            ? fetch('/api/customers', { cache: 'no-store' }).then(response => response.ok ? response.json() : [])
            : [],
        ])
        if (cancelled) return

        setUsers(usersData)
        setCatalog(roleCatalog)
        setCustomers(customersData)
        setError(null)
      } catch (error) {
        if (cancelled) return
        console.error('Failed to load page data:', error)
        setError('Could not load user information.')
      } finally {
        if (!cancelled) setLoading(false)
      }
    }

    loadData()

    return () => {
      cancelled = true
    }
  }, [canReadUsers, canManageRoles])

  function openInviteForm() {
    setInviteSuccess(null)
    setShowInviteForm(true)
  }

  async function handleInvited(email: string) {
    setInviteSuccess(`Invitation successfully sent to ${email}.`)
    setShowInviteForm(false)

    try {
      const updatedUsers = await getUsers()
      setUsers(updatedUsers)
      setError(null)
      await refreshRoleCounts()
    } catch (refreshError) {
      console.error('Failed to refresh users:', refreshError)
    }
  }

  if (!canReadUsers) {
    return <main className={styles.main}><p role="alert">You do not have access to Users & Roles.</p></main>
  }

  return (
    <>
      <main className={styles.main}>
        <div className={styles.pageHeader}>
          <h1>Users & roles</h1>

          <p>
            Who can do what. Roles set the permissions;
            the link to customers decides which data someone sees.
          </p>
        </div>

        {/* USERS */}

        <UsersTable
          users={users}
          loading={loading}
          error={error}
          currentUserId={currentUser?.id}
          canResetMfa={canResetMfa}
          canUpdateUsers={canUpdateUsers}
          canDeleteUsers={canDeleteUsers}
          canInviteUsers={canInviteUsers}
          canManageAccess={Boolean(catalog)}
          inviteSuccess={inviteSuccess}
          accessError={accessError}
          onInvite={openInviteForm}
          onOpenActions={setActionMenu}
        />

        {userAction && (
          <UserActionDialog {...userAction} onCancel={() => setUserAction(null)} onSaved={updated => {
            setUsers(current => updated
              ? current.map(user => user.id === userAction.user.id ? updated : user)
              : current.filter(user => user.id !== userAction.user.id))
            setUserAction(null)
            if (!updated) void refreshRoleCounts().catch(() => undefined)
          }} />
        )}

        {actionMenu && (
          <UserActionsMenu
            menu={actionMenu}
            onClose={() => setActionMenu(null)}
            onAction={action => {
              setUserAction({ user: actionMenu.user, action })
              setActionMenu(null)
            }}
            onEditAccess={() => {
              void editUserAccess(actionMenu.user)
              setActionMenu(null)
            }}
            onShowRemoval={() => {
              setRemovalMenu(actionMenu)
              setActionMenu(null)
            }}
            onResetMfa={() => {
              setMfaResetUser(actionMenu.user)
              setActionMenu(null)
            }}
          />
        )}

        {mfaResetUser && <ResetMfaDialog user={mfaResetUser} onClose={() => setMfaResetUser(null)} />}

        {removalMenu && (
          <UserRemovalMenu
            menu={removalMenu}
            onClose={() => setRemovalMenu(null)}
            onAction={action => {
              setUserAction({ user: removalMenu.user, action })
              setRemovalMenu(null)
            }}
          />
        )}

        {catalog && viewedRole && (
          <RolePermissionsDialog role={viewedRole} permissions={catalog.permissions} onClose={() => setViewedRole(null)} />
        )}

        {roleMenu && (
          <RoleActionsMenu
            role={roleMenu}
            onClose={() => setRoleMenu(null)}
            onEdit={() => {
              setEditor({ mode: 'role', initial: roleMenu })
              setRoleMenu(null)
            }}
            onDelete={() => {
              setRoleToDelete(roleMenu)
              setRoleMenu(null)
            }}
          />
        )}

        {roleToDelete && (
          <DeleteRoleDialog
            role={roleToDelete}
            onClose={() => setRoleToDelete(null)}
            onDeleted={async () => {
              await refreshAccess()
              setRoleToDelete(null)
            }}
          />
        )}

        {catalog && editor && (
          <RoleEditor key={editor.target ?? editor.initial.name} {...editor}
            userName={users.find(user => user.id === editor.target)?.name}
            catalog={catalog} customers={customers} onSaved={refreshAccess} onCancel={() => setEditor(null)} />
        )}

        {(catalog || (canManageRoles && loading)) && (
          <RolesTable
            roles={catalog?.roles}
            onCreate={() => setEditor({ mode: 'create', initial: { name: '', permissions: [] } })}
            onViewPermissions={setViewedRole}
            onOpenActions={setRoleMenu}
          />
        )}
      </main>

      {/* INVITE USER MODAL */}

      {showInviteForm && canInviteUsers && (
        <InviteUserDialog
          roles={catalog?.roles}
          customers={customers}
          onClose={() => setShowInviteForm(false)}
          onInvited={email => void handleInvited(email)}
        />
      )}
    </>
  )
}
