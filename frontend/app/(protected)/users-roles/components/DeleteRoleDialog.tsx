'use client'

import { useState, type SubmitEvent } from 'react'
import Button from '../../../../src/components/ui/Button'
import { roleRequest } from '../../../../src/services/roles'
import { roleLabel } from '../../../../src/types/roleLabels'
import type { RoleAccess } from '../../../../src/types/role'
import UserDialog from './UserDialog'
import styles from '../page.module.css'

type DeleteRoleDialogProps = {
  role: RoleAccess
  onClose: () => void
  onDeleted: () => Promise<void>
}

export default function DeleteRoleDialog({ role, onClose, onDeleted }: DeleteRoleDialogProps) {
  const [deleting, setDeleting] = useState(false)
  const [error, setError] = useState('')

  async function deleteRole(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()

    setDeleting(true)
    setError('')
    try {
      await roleRequest(`/${encodeURIComponent(role.name)}`, 'DELETE')
      await onDeleted()
    } catch (error) {
      setError(error instanceof Error ? error.message : 'Could not delete the role.')
    } finally {
      setDeleting(false)
    }
  }

  function close() {
    if (deleting) return

    onClose()
  }

  return (
    <UserDialog title={`Delete ${roleLabel(role.name, role.displayName)}?`}
      busy={deleting} onClose={close}>
      <form className={styles.inviteForm} onSubmit={deleteRole}>
        <p>This permanently removes the role and its permissions. No users have this role.</p>
        <div className={styles.inviteActions}>
          {error && <p role="alert" className={styles.inviteError}>{error}</p>}
          <Button variant="secondary" data-autofocus disabled={deleting} onClick={close}>Cancel</Button>
          <Button type="submit" loading={deleting} className={styles.dangerButton}>Delete role</Button>
        </div>
      </form>
    </UserDialog>
  )
}
