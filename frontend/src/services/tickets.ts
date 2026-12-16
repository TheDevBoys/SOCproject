import { apiFetch } from './api'
import type { Ticket, TicketAssignee, TicketHistoryItem, TicketStatus } from '../types/ticket'

export function getTickets() {
  return apiFetch<Ticket[]>('/tickets')
}

// One case for the detail page. 404 when it does not exist or belongs to another customer.
export function getTicket(id: number) {
  return apiFetch<Ticket>(`/tickets/${id}`)
}

// What happened on a case, newest first.
export function getTicketHistory(id: number) {
  return apiFetch<TicketHistoryItem[]>(`/tickets/${id}/history`)
}

// A reason is required for "Waiting on customer": it pauses the SLA.
export function updateTicketStatus(id: number, status: TicketStatus, reason?: string) {
  return apiFetch<Ticket>(`/tickets/${id}/status`, { method: 'PATCH', body: { status, reason } })
}

// The colleagues this case can be assigned to.
export function getTicketAssignees(id: number) {
  return apiFetch<TicketAssignee[]>(`/tickets/${id}/assignees`)
}

// userId null removes the assignment.
export function assignTicket(id: number, userId: string | null) {
  return apiFetch<Ticket>(`/tickets/${id}/assign`, { method: 'PATCH', body: { assignedUserId: userId } })
}

export function escalateTicket(id: number) {
  return apiFetch<Ticket>(`/tickets/${id}/escalate`, { method: 'PATCH' })
}
