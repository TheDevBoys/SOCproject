'use client'

import { useState, type FormEvent } from 'react'
import Button from '../../../../src/components/ui/Button'
import { escalateTicket, maxEscalationReasonLength } from '../../../../src/services/tickets'
import type { Ticket } from '../../../../src/types/ticket'
import Dialog, { DialogActions, DialogForm } from '../../../../src/components/ui/Dialog'
import TextArea from '../../../../src/components/ui/TextArea'

type EscalateCaseDialogProps = {
  ticket: Pick<Ticket, 'id' | 'tier'>
  caseReference: string
  onClose: () => void
  onEscalated: (ticket: Ticket) => void
}

// Escalating needs a reason (#127): it is saved in the timeline with your name and the time,
// so the next tier knows why the case is with them.
export default function EscalateCaseDialog({ ticket, caseReference, onClose, onEscalated }: EscalateCaseDialogProps) {
  const [reason, setReason] = useState('')
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const nextTier = ticket.tier + 1

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (saving) return

    if (reason.trim() === '') {
      setError('Enter a reason for the escalation.')
      return
    }

    setError(null)
    setSaving(true)
    try {
      onEscalated(await escalateTicket(ticket.id, reason.trim()))
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not escalate the case.')
      setSaving(false)
    }
  }

  return (
    <Dialog
      title={`Escalate ${caseReference} to Tier ${nextTier}`}
      description={`The case moves to the Tier ${nextTier} queue without an owner. Tier ${ticket.tier} can still view it, but can no longer change it.`}
      busy={saving}
      onClose={onClose}
    >
      <DialogForm onSubmit={save}>
        <TextArea
          label="Reason"
          hint={`Saved in the timeline with your name and the time. ${reason.length}/${maxEscalationReasonLength} characters.`}
          value={reason}
          onChange={event => setReason(event.target.value)}
          maxLength={maxEscalationReasonLength}
          placeholder="For example: signs of lateral movement, needs Tier 2 analysis"
          disabled={saving}
          required
          data-autofocus
        />
        <DialogActions error={error}>
          <Button variant="secondary" disabled={saving} onClick={onClose}>Cancel</Button>
          <Button type="submit" loading={saving}>Escalate to Tier {nextTier}</Button>
        </DialogActions>
      </DialogForm>
    </Dialog>
  )
}
