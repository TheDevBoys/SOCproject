import Button from '../../../../src/components/ui/Button'
import { roleLabel } from '../../../../src/types/roleLabels'
import type { RoleAccess } from '../../../../src/types/role'
import styles from '../page.module.css'

type RolesTableProps = {
  roles?: RoleAccess[]
  onCreate: () => void
  onViewPermissions: (role: RoleAccess) => void
  onOpenActions: (role: RoleAccess) => void
}

export default function RolesTable({ roles, onCreate, onViewPermissions, onOpenActions }: RolesTableProps) {
  return (
    <section className={styles.card} aria-labelledby="roles-heading">
      <div className={styles.cardHeader}>
        <h2 id="roles-heading">Roles and permissions</h2>
        <Button type="button" disabled={!roles} onClick={onCreate}>
          New role
        </Button>
      </div>
      <div className={styles.tableWrapper}>
        <table className={styles.permissionsTable}>
          <thead>
            <tr><th>Role</th><th>Users</th><th>Permissions</th><th>Actions</th></tr>
          </thead>
          <tbody>
            {roles?.map(role => (
              <tr key={role.name}>
                <td>{roleLabel(role.name, role.displayName)}</td>
                <td>{role.userCount ?? 0}</td>
                <td>
                  {role.permissions.length ? (
                    <button type="button" className={styles.permissionCount}
                      aria-haspopup="dialog"
                      aria-label={`View permissions for ${roleLabel(role.name, role.displayName)}`}
                      onClick={() => onViewPermissions(role)}>
                      {role.permissions.length} {role.permissions.length === 1 ? 'permission' : 'permissions'}
                    </button>
                  ) : '—'}
                </td>
                <td>{role.name !== 'Superuser' && (
                  <button type="button" className={styles.userActions}
                    aria-label={`Actions for ${roleLabel(role.name, role.displayName)}`}
                    aria-haspopup="dialog"
                    onClick={() => onOpenActions(role)}>
                    ⋯
                  </button>
                )}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  )
}
