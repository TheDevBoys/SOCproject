import Button from '../../../../src/components/ui/Button'
import type { User } from '../../../../src/types/user'
import UserDialog from './UserDialog'
import styles from '../page.module.css'

export type UserActionMenu = {
  user: User
  canEdit: boolean
  canEditAccess: boolean
  canChangeStatus: boolean
  canDelete: boolean
  canResetMfa: boolean
}

export type UserAction = 'edit' | 'delete' | 'status'

function RemovalActions({ menu, onSelect }: { menu: UserActionMenu; onSelect: (action: 'status' | 'delete') => void }) {
  return (
    <>
      {menu.canChangeStatus && (
        <Button variant="secondary" className={menu.user.status === 'Active' ? styles.warningText : undefined}
          onClick={() => onSelect('status')}>
          {menu.user.status === 'Active' ? 'Deactivate user' : 'Reactivate user'}
        </Button>
      )}
      {menu.canDelete && (
        <Button variant="secondary" className={styles.dangerText} onClick={() => onSelect('delete')}>Delete user</Button>
      )}
    </>
  )
}

type UserActionsMenuProps = {
  menu: UserActionMenu
  onClose: () => void
  onAction: (action: UserAction) => void
  onEditAccess: () => void
  onShowRemoval: () => void
  onResetMfa: () => void
}

export default function UserActionsMenu({ menu, onClose, onAction, onEditAccess, onShowRemoval, onResetMfa }: UserActionsMenuProps) {
  return (
    <UserDialog title={menu.user.name} description={menu.user.email} onClose={onClose}>
      <div className={styles.actionList}>
        {menu.canEdit && (
          <Button variant="secondary" onClick={() => onAction('edit')}>Edit details</Button>
        )}
        {menu.canEditAccess && (
          <Button variant="secondary" onClick={onEditAccess}>Edit role and permissions</Button>
        )}
        {menu.canResetMfa && (
          <Button variant="secondary" className={styles.warningText} onClick={onResetMfa}>Reset MFA</Button>
        )}
        {menu.canChangeStatus && menu.canDelete ? (
          <Button variant="secondary" className={styles.dangerText} onClick={onShowRemoval}>
            {menu.user.status === 'Active' ? 'Deactivate or delete' : 'Reactivate or delete'}
          </Button>
        ) : (
          <RemovalActions menu={menu} onSelect={onAction} />
        )}
      </div>
    </UserDialog>
  )
}

export function UserRemovalMenu({ menu, onClose, onAction }: Pick<UserActionsMenuProps, 'menu' | 'onClose' | 'onAction'>) {
  return (
    <UserDialog title={`${menu.user.status === 'Active' ? 'Deactivate' : 'Reactivate'} or delete ${menu.user.name}`}
      description={menu.user.email} onClose={onClose}>
      <div className={`${styles.actionList} ${styles.actionRow}`}>
        <RemovalActions menu={menu} onSelect={onAction} />
      </div>
    </UserDialog>
  )
}
