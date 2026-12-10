import { apiFetch } from './api'
import type { Ticket, TicketStatus } from '../types/ticket'

export function getTickets() {
  return apiFetch<Ticket[]>('/tickets')
}

// A reason is required for "Waiting on customer": it pauses the SLA.
export function updateTicketStatus(id: number, status: TicketStatus, reason?: string) {
  return apiFetch<Ticket>(`/tickets/${id}/status`, { method: 'PATCH', body: { status, reason } })
}

// userId null removes the assignment.
export function assignTicket(id: number, userId: string | null) {
  return apiFetch<Ticket>(`/tickets/${id}/assign`, { method: 'PATCH', body: { assignedUserId: userId } })
}

export function escalateTicket(id: number) {
  return apiFetch<Ticket>(`/tickets/${id}/escalate`, { method: 'PATCH' })
}
