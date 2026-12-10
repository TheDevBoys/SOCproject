import Button from '../../../../src/components/ui/Button'
import { roleLabel } from '../../../../src/types/roleLabels'
import type { RoleAccess } from '../../../../src/types/role'
import UserDialog from './UserDialog'
import styles from '../page.module.css'

type RoleActionsMenuProps = {
  role: RoleAccess
  onClose: () => void
  onEdit: () => void
  onDelete: () => void
}

export default function RoleActionsMenu({ role, onClose, onEdit, onDelete }: RoleActionsMenuProps) {
  const userCount = role.userCount ?? 0

  return (
    <UserDialog title={roleLabel(role.name, role.displayName)} onClose={onClose}>
      <div className={styles.actionList}>
        <Button variant="secondary" onClick={onEdit}>Edit role and permissions</Button>
        <Button variant="secondary" className={styles.dangerText} disabled={userCount > 0} onClick={onDelete}>Delete role</Button>
        {userCount > 0 && (
          <p className={styles.inviteHint}>
            {userCount === 1 ? '1 user has' : `${userCount} users have`} this role.
            Assign them another role before deleting it.
          </p>
        )}
      </div>
    </UserDialog>
  )
}
