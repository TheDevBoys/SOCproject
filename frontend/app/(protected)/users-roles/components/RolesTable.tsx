import Button from '../../../../src/components/ui/Button'
import { roleLabel } from '../../../../src/types/roleLabels'
import type { RoleAccess } from '../../../../src/types/role'
import Card from '../../../../src/components/ui/Card'
import Table from '../../../../src/components/ui/Table'
import styles from '../page.module.css'

type RolesTableProps = {
  roles?: RoleAccess[]
  onCreate: () => void
  onViewPermissions: (role: RoleAccess) => void
  onOpenActions: (role: RoleAccess) => void
}

export default function RolesTable({ roles, onCreate, onViewPermissions, onOpenActions }: RolesTableProps) {
  return (
    <Card
      title="Roles and permissions"
      titleId="roles-heading"
      actions={<Button disabled={!roles} onClick={onCreate}>New role</Button>}
      flush
    >
      <Table minWidth={600} className={styles.permissionsTable}>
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
                  <Button variant="secondary" size="small"
                    aria-haspopup="dialog"
                    aria-label={`${role.permissions.length} ${role.permissions.length === 1 ? 'permission' : 'permissions'} for ${roleLabel(role.name, role.displayName)}`}
                    onClick={() => onViewPermissions(role)}>
                    {role.permissions.length} {role.permissions.length === 1 ? 'permission' : 'permissions'}
                  </Button>
                ) : '-'}
              </td>
              <td role="cell" data-label="Actions">{role.name !== 'Superuser' && (
                <Button variant="secondary" size="small"
                  aria-label={`Actions for ${roleLabel(role.name, role.displayName)}`}
                  aria-haspopup="dialog"
                  onClick={() => onOpenActions(role)}>
                  ⋯
                </Button>
              )}</td>
            </tr>
          ))}
        </tbody>
      </Table>
    </Card>
  )
}
