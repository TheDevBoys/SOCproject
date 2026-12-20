import { apiFetch } from './api'
import type { CustomerSummary } from '../types/customer'
import type { NewTicket, Ticket, TicketAssignee, TicketFilters, TicketHistoryItem, TicketStatus } from '../types/ticket'

export const noTicketFilters: TicketFilters = { customerId: '', priority: '', from: '', to: '' }

// Builds "?customerId=1&from=..." from the filters that are filled in.
// The days are days in the user's own time zone; "to" includes the whole day.
export function ticketQuery(filters: TicketFilters): string {
  const params = new URLSearchParams()
  if (filters.customerId) params.set('customerId', filters.customerId)
  if (filters.priority) params.set('priority', filters.priority)
  if (filters.from) params.set('from', new Date(`${filters.from}T00:00:00`).toISOString())
  if (filters.to) params.set('to', new Date(`${filters.to}T23:59:59.999`).toISOString())

  const query = params.toString()
  return query && `?${query}`
}

export function getTickets(filters: TicketFilters = noTicketFilters) {
  return apiFetch<Ticket[]>(`/tickets${ticketQuery(filters)}`)
}

// The customers the signed-in user may create a case for.
export function getCustomersForNewTicket() {
  return apiFetch<CustomerSummary[]>('/tickets/customers')
}

export function createTicket(input: NewTicket) {
  return apiFetch<Ticket>('/tickets', { method: 'POST', body: input })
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

// The backend accepts a reason of at most this many characters (DTOs/EscalateTicketDto.cs).
export const maxEscalationReasonLength = 500

// A reason is required (#127). It is saved in the timeline with your name and the time.
export function escalateTicket(id: number, reason: string) {
  return apiFetch<Ticket>(`/tickets/${id}/escalate`, { method: 'PATCH', body: { reason } })
}

// The backend accepts an explanation and attention points of at most this many characters each
// (Models/TicketHandover.cs).
export const maxHandoverTextLength = 1000

export type Handover = {
  toUserId: string
  explanation: string
  // Optional.
  attentionPoints?: string
}

// Hands your own case over to a colleague (#80). They become the owner; the timeline shows
// who handed it over, to whom and when, with the explanation and attention points for colleagues.
export function handoverTicket(id: number, handover: Handover) {
  return apiFetch<Ticket>(`/tickets/${id}/handover`, { method: 'PATCH', body: handover })
}

export function ticketsExportUrl(filters: TicketFilters) {
  return `/api/tickets/export${ticketQuery(filters)}`
}

export function ticketPdfUrl(id: number) {
  return `/api/tickets/${id}/export`
}

export const maxReportTextLength = 4000

export type NewIncidentReport = {
  summary: string
  recommendations?: string
}

export function createIncidentReport(id: number, report: NewIncidentReport) {
  return apiFetch<null>(`/tickets/${id}/report`, { method: 'POST', body: report })
}

export function incidentReportUrl(id: number) {
  return `/api/tickets/${id}/report`
}
