import Badge from '../../../../src/components/ui/Badge'
import { roleLabel } from '../../../../src/types/roleLabels'
import type { PermissionInfo, RoleAccess } from '../../../../src/types/role'
import UserDialog from './UserDialog'
import styles from '../page.module.css'

type RolePermissionsDialogProps = {
  role: RoleAccess
  permissions: PermissionInfo[]
  onClose: () => void
}

export default function RolePermissionsDialog({ role, permissions, onClose }: RolePermissionsDialogProps) {
  return (
    <UserDialog title={`Permissions for ${roleLabel(role.name, role.displayName)}`} onClose={onClose}>
      <dl className={styles.permissionList}>
        {permissions.filter(permission => role.permissions.includes(permission.key)).map(permission => (
          <div className={styles.permissionDetails} key={permission.key}>
            <dt>
              {permission.name}
              {!permission.isAssignable && (
                <Badge>Not assignable</Badge>
              )}
            </dt>
            <dd><code className={styles.permissionKey}>{permission.key}</code></dd>
            {permission.description && <dd>{permission.description}</dd>}
          </div>
        ))}
      </dl>
    </UserDialog>
  )
}
