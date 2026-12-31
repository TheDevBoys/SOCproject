import Button from '../../../../src/components/ui/Button'
import { roleLabel } from '../../../../src/types/roleLabels'
import type { RoleAccess } from '../../../../src/types/role'
import styles from '../page.module.css'
import cardStyles from '../../../../src/components/ui/CardTable.module.css'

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
        <div className={styles.cardTitle}>
          <h2 id="roles-heading">Roles and permissions</h2>
        </div>
        <Button type="button" disabled={!roles} onClick={onCreate}>
          New role
        </Button>
      </div>
      <div className={styles.tableWrapper}>
        <table className={`${styles.permissionsTable} ${cardStyles.cards}`} role="table">
          <thead>
            <tr><th>Role</th><th>Users</th><th>Permissions</th><th>Actions</th></tr>
          </thead>
          <tbody>
            {roles?.map(role => (
              <tr role="row" key={role.name}>
                <td role="cell" data-label="Role">{roleLabel(role.name, role.displayName)}</td>
                <td role="cell" data-label="Users">{role.userCount ?? 0}</td>
                <td role="cell" data-label="Permissions">
                  {role.permissions.length ? (
                    <button type="button" className={styles.permissionCount}
                      aria-haspopup="dialog"
                      aria-label={`${role.permissions.length} ${role.permissions.length === 1 ? 'permission' : 'permissions'} for ${roleLabel(role.name, role.displayName)}`}
                      onClick={() => onViewPermissions(role)}>
                      {role.permissions.length} {role.permissions.length === 1 ? 'permission' : 'permissions'}
                    </button>
                  ) : '—'}
                </td>
                <td role="cell" data-label="Actions">{role.name !== 'Superuser' && (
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
