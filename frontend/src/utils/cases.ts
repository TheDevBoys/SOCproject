import type { Ticket, TicketStatus } from '../types/ticket'

// Shorter names in the "Change status" dropdown, so it stays narrow.
// The value sent to the backend stays the full status.
export const statusOptionLabels: Record<TicketStatus, string> = {
  New: 'New',
  Open: 'Open',
  'Waiting on customer': 'Waiting',
  Resolved: 'Resolved',
  Closed: 'Closed',
}

const maxWaitingReasonLength = 500

export function caseReference(id: number) {
  return `CASE-${String(id).padStart(4, '0')}`
}

// Resolved and closed cases are no longer open work for the SOC.
export function isFinished(ticket: Pick<Ticket, 'status'>) {
  return ticket.status === 'Resolved' || ticket.status === 'Closed'
}

export function ownerLabel(ticket: Pick<Ticket, 'assignedUserName' | 'tier'>) {
  return ticket.assignedUserName ? `${ticket.assignedUserName} (T${ticket.tier})` : `Tier ${ticket.tier} queue`
}

function promptWaitingReason(id: number): string | null {
  const basePrompt = `What are you waiting for from the customer on ${caseReference(id)}? The resolution time pauses until the customer responds.`
  let message = basePrompt
  let value = ''

  while (true) {
    const answer = window.prompt(message, value)
    if (answer === null) return null
    const trimmed = answer.trim()
    if (trimmed.length >= 1 && trimmed.length <= maxWaitingReasonLength) {
      return trimmed
    }
    value = answer
    message = `${basePrompt}\n\nEnter a reason of 1–${maxWaitingReasonLength} characters.`
  }
}

export function confirmStatusChange(id: number, status: TicketStatus): { confirmed: boolean; reason?: string } {
  // The SLA requires a reason when a case waits on the customer.
  if (status === 'Waiting on customer') {
    const reason = promptWaitingReason(id)
    return reason === null ? { confirmed: false } : { confirmed: true, reason }
  }

  if (status === 'Closed') {
    return { confirmed: window.confirm(`Close ${caseReference(id)}? A closed case cannot be reopened.`) }
  }

  return { confirmed: true }
}
