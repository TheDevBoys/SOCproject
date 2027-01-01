'use client'

import { useState, type SubmitEvent } from 'react'
import Button from '../../../../src/components/ui/Button'
import { inviteUser } from '../../../../src/services/invitation'
import { roleLabel } from '../../../../src/types/roleLabels'
import type { RoleAccess } from '../../../../src/types/role'
import type { UserRole } from '../../../../src/types/user'
import Dialog, { DialogActions, DialogForm } from '../../../../src/components/ui/Dialog'
import DropDown from '../../../../src/components/ui/DropDown'
import TextField from '../../../../src/components/ui/TextField'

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
    <Dialog title="Invite a new user"
      description="Send an invitation to create an account in the SOC management system."
      busy={inviting} onClose={closeInviteForm}>
      <DialogForm onSubmit={handleInvite}>
        <TextField
          id="invite-name"
          label="Full name"
          value={inviteName}
          onChange={event => setInviteName(event.target.value)}
          required
          maxLength={100}
          autoComplete="name"
          disabled={inviting}
          placeholder="Enter full name"
          data-autofocus
        />
        <TextField
          id="invite-email"
          label="Email address"
          hint="An invitation link will be sent to this address."
          type="email"
          value={inviteEmail}
          onChange={event => setInviteEmail(event.target.value)}
          required
          autoComplete="email"
          disabled={inviting}
          placeholder="name@company.com"
        />
        <DropDown
          id="invite-role"
          label="User role"
          hint="This role determines the user's permissions."
          value={inviteRole}
          onChange={event => setInviteRole(event.target.value as UserRole)}
          required
          disabled={inviting}
        >
          {availableRoles.map(role => (
            <option key={role} value={role}>
              {roleLabel(role, roles?.find(item => item.name === role)?.displayName)}
            </option>
          ))}
        </DropDown>
        {inviteRole === 'Customer' && (
          <DropDown label="Customer" required disabled={inviting}
            value={inviteCustomer} onChange={event => setInviteCustomer(event.target.value)}>
            <option value="">Select a customer</option>
            {customers.map(customer => <option key={customer.id} value={customer.id}>{customer.name}</option>)}
          </DropDown>
        )}
        <DialogActions error={inviteError}>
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
        </DialogActions>
      </DialogForm>
    </Dialog>
  )
}
