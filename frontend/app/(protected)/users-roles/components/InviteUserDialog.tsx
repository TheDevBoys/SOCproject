'use client'

import { useState, type SubmitEvent } from 'react'
import Button from '../../../../src/components/ui/Button'
import { inviteUser } from '../../../../src/services/invitation'
import { roleLabel } from '../../../../src/types/roleLabels'
import type { RoleAccess } from '../../../../src/types/role'
import type { UserRole } from '../../../../src/types/user'
import UserDialog from './UserDialog'
import styles from '../page.module.css'

type InviteUserDialogProps = {
  roles?: RoleAccess[]
  customers: { id: number; name: string }[]
  onClose: () => void
  onInvited: (email: string) => void
}

export default function InviteUserDialog({ roles, customers, onClose, onInvited }: InviteUserDialogProps) {
  const [inviteName, setInviteName] = useState('')
  const [inviteEmail, setInviteEmail] = useState('')
  const [inviteCustomer, setInviteCustomer] = useState('')
  const [inviteRole, setInviteRole] = useState<UserRole>('Tier1')

  const [inviting, setInviting] = useState(false)
  const [inviteError, setInviteError] = useState<string | null>(null)
  const availableRoles = roles?.map(role => role.name) ?? ['Tier1']

  function closeInviteForm() {
    if (inviting) return

    onClose()
  }

  async function handleInvite(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()

    if (inviting) return

    setInviteError(null)
    setInviting(true)

    const email = inviteEmail.trim()

    try {
      await inviteUser({
        name: inviteName.trim(),
        email,
        role: inviteRole,
        customerId: inviteRole === 'Customer' ? Number(inviteCustomer) : undefined,
      })

      onInvited(email)
    } catch (error) {
      console.error('Failed to invite user:', error)

      setInviteError(
        error instanceof Error
          ? error.message
          : 'Could not send invitation.'
      )
    } finally {
      setInviting(false)
    }
  }

  return (
    <UserDialog title="Invite a new user"
      description="Send an invitation to create an account in the SOC management system."
      busy={inviting} onClose={closeInviteForm}>
      <form
        onSubmit={handleInvite}
        className={styles.inviteForm}
      >
        {/* FULL NAME */}

        <div className={styles.inviteField}>
          <label
            htmlFor="invite-name"
            className={styles.inviteLabel}
          >
            Full name
          </label>

          <input
            id="invite-name"
            className={styles.inviteInput}
            type="text"
            value={inviteName}
            onChange={event =>
              setInviteName(event.target.value)
            }
            required
            maxLength={100}
            autoComplete="name"
            disabled={inviting}
            placeholder="Enter full name"
            autoFocus
          />
        </div>

        {/* EMAIL */}

        <div className={styles.inviteField}>
          <label
            htmlFor="invite-email"
            className={styles.inviteLabel}
          >
            Email address
          </label>

          <input
            id="invite-email"
            className={styles.inviteInput}
            type="email"
            value={inviteEmail}
            onChange={event =>
              setInviteEmail(event.target.value)
            }
            required
            autoComplete="email"
            disabled={inviting}
            placeholder="name@company.com"
          />

          <p className={styles.inviteHint}>
            An invitation link will be sent to this address.
          </p>
        </div>

        {/* ROLE */}

        <div className={styles.inviteField}>
          <label
            htmlFor="invite-role"
            className={styles.inviteLabel}
          >
            User role
          </label>

          <select
            id="invite-role"
            className={styles.inviteInput}
            value={inviteRole}
            onChange={event =>
              setInviteRole(event.target.value as UserRole)
            }
            required
            disabled={inviting}
          >
            {availableRoles.map(role => (
              <option key={role} value={role}>
                {roleLabel(role, roles?.find(item => item.name === role)?.displayName)}
              </option>
            ))}
          </select>

          <p className={styles.inviteHint}>
            This role determines the user's permissions.
          </p>
        </div>

        {/* ERROR MESSAGE */}

        {inviteRole === 'Customer' && (
          <label className={styles.inviteField}>
            Customer
            <select className={styles.inviteInput} required disabled={inviting}
              value={inviteCustomer} onChange={event => setInviteCustomer(event.target.value)}>
              <option value="">Select a customer</option>
              {customers.map(customer => <option key={customer.id} value={customer.id}>{customer.name}</option>)}
            </select>
          </label>
        )}

        {inviteError && (
          <p
            role="alert"
            className={styles.inviteError}
          >
            {inviteError}
          </p>
        )}

        {/* ACTION BUTTONS */}

        <div className={styles.inviteActions}>
          <Button variant="secondary"
            type="button"
            disabled={inviting}
            onClick={closeInviteForm}
          >
            Cancel
          </Button>

          <Button
            type="submit"
            disabled={inviting}
          >
            {inviting
              ? 'Sending invitation...'
              : 'Send invitation'}
          </Button>
        </div>
      </form>
    </UserDialog>
  )
}
