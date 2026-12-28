import type { Priority, TicketSla } from './sla'

// The statuses from the standard SLA: New -> Open -> Waiting on customer -> Resolved -> Closed.
export type TicketStatus = 'New' | 'Open' | 'Waiting on customer' | 'Resolved' | 'Closed'

export type Severity = 'Low' | 'Medium' | 'High' | 'Critical'

// Mirrors DTOs/TicketDto.cs.
export type Ticket = {
  canModify: boolean
  canDownloadEvidence: boolean
  hasReport: boolean
  id: number
  title: string
  description: string
  status: TicketStatus
  severity: Severity
  priority: Priority
  // UTC, without a time zone suffix. Read it with parseApiDate.
  createdAt: string
  customerId: number
  customerName: string
  assignedUserId: string | null
  assignedUserName: string | null
  sla: TicketSla | null
  // The statuses this ticket may change to now.
  nextStatuses: TicketStatus[]
  alertCount: number
  lastUpdated: string
  tier: number
  escalatedByName: string | null
}

// Mirrors DTOs/CreateTicketDto.cs. The backend sets the status, tier and SLA timers.
export type NewTicket = {
  title: string
  description: string
  severity: Severity
  // Empty: the backend uses the severity.
  priority: Priority | ''
  customerId: number
}

// The filters on the Cases page. Empty = no filter. Dates are "2026-12-16".
export type TicketFilters = {
  customerId: string
  priority: Priority | ''
  from: string
  to: string
}

// Mirrors DTOs/TicketAssigneeDto.cs: a colleague who can handle this case.
export type TicketAssignee = {
  id: string
  name: string
  // Role key, for example "Tier2".
  role: string
}

// Mirrors DTOs/TicketHistoryDto.cs: one line in the history of a case.
// The notes of a handover (#80). Internal: customers get null instead.
export type TicketHandoverNotes = {
  toUserName: string
  explanation: string
  attentionPoints: string | null
}

export type TicketHistoryItem = {
  id: number
  action: string
  // UTC, without a time zone suffix. Read it with parseApiDate.
  timestamp: string
  userId: string
  userName: string
  // Only on a "Handed over to ..." line, and only for SOC staff.
  handover?: TicketHandoverNotes | null
}
