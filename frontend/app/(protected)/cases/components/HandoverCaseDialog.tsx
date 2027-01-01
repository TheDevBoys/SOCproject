'use client'

import { useState, type FormEvent } from 'react'
import Button from '../../../../src/components/ui/Button'
import DropDown from '../../../../src/components/ui/DropDown'
import { handoverTicket, maxHandoverTextLength } from '../../../../src/services/tickets'
import type { Ticket, TicketAssignee } from '../../../../src/types/ticket'
import Dialog, { DialogActions, DialogForm } from '../../../../src/components/ui/Dialog'
import TextArea from '../../../../src/components/ui/TextArea'

type HandoverCaseDialogProps = {
  ticketId: number
  caseReference: string
  // Colleagues who can take the case over, without yourself.
  colleagues: TicketAssignee[]
  roleLabel: (role: string) => string
  onClose: () => void
  onHandedOver: (ticket: Ticket) => void
}

type FieldErrors = { recipient?: string; explanation?: string }

// Hands your own case over to a colleague (#80, #81). The explanation is required; the attention
// points are optional. Both are shown to colleagues in the timeline, not to the customer.
export default function HandoverCaseDialog({
  ticketId, caseReference, colleagues, roleLabel, onClose, onHandedOver,
}: HandoverCaseDialogProps) {
  const [recipient, setRecipient] = useState('')
  const [explanation, setExplanation] = useState('')
  const [attentionPoints, setAttentionPoints] = useState('')
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({})
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (saving) return

    // Say which field is missing, instead of only blocking the button.
    const missing: FieldErrors = {
      recipient: recipient === '' ? 'Choose who takes over the case.' : undefined,
      explanation: explanation.trim() === '' ? 'Enter an explanation for the handover.' : undefined,
    }
    setFieldErrors(missing)
    if (missing.recipient || missing.explanation) return

    setError(null)
    setSaving(true)
    try {
      onHandedOver(await handoverTicket(ticketId, {
        toUserId: recipient,
        explanation: explanation.trim(),
        attentionPoints: attentionPoints.trim() || undefined,
      }))
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not hand over the case.')
      setSaving(false)
    }
  }

  return (
    <Dialog
      title={`Hand over ${caseReference}`}
      description="Your colleague becomes the owner and finds the case under My cases. The explanation and attention points are shown in the timeline to colleagues, not to the customer."
      busy={saving}
      onClose={onClose}
    >
      <DialogForm onSubmit={save} noValidate>
        <DropDown
          id="handover-recipient"
          label="Hand over to"
          value={recipient}
          onChange={event => {
            setRecipient(event.target.value)
            setFieldErrors(current => ({ ...current, recipient: undefined }))
          }}
          error={fieldErrors.recipient}
          disabled={saving}
          required
          data-autofocus
        >
          <option value="" disabled>Choose a colleague</option>
          {colleagues.map(colleague => (
            <option key={colleague.id} value={colleague.id}>{colleague.name} ({roleLabel(colleague.role)})</option>
          ))}
        </DropDown>

        <TextArea
          label="Explanation"
          value={explanation}
          onChange={event => {
            setExplanation(event.target.value)
            setFieldErrors(current => ({ ...current, explanation: undefined }))
          }}
          error={fieldErrors.explanation}
          maxLength={maxHandoverTextLength}
          placeholder="Why you hand it over and how far the work is"
          disabled={saving}
          required
        />

        <TextArea
          label="Attention points (optional)"
          value={attentionPoints}
          onChange={event => setAttentionPoints(event.target.value)}
          maxLength={maxHandoverTextLength}
          placeholder="For example: customer contact responds slowly, host X still needs checking"
          disabled={saving}
        />

        <DialogActions error={error}>
          <Button variant="secondary" disabled={saving} onClick={onClose}>Cancel</Button>
          <Button type="submit" loading={saving}>Hand over</Button>
        </DialogActions>
      </DialogForm>
    </Dialog>
  )
}
