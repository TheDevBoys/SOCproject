import type { Priority, TicketSla } from './sla'

// The statuses from the standard SLA: New -> Open -> Waiting on customer -> Resolved -> Closed.
export type TicketStatus = 'New' | 'Open' | 'Waiting on customer' | 'Resolved' | 'Closed'

export type Severity = 'Low' | 'Medium' | 'High' | 'Critical'

// Mirrors DTOs/TicketDto.cs.
export type Ticket = {
  canModify: boolean
  canDownloadEvidence: boolean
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

// Mirrors DTOs/TicketAssigneeDto.cs: a colleague who can handle this case.
export type TicketAssignee = {
  id: string
  name: string
  // Role key, for example "Tier2".
  role: string
}

// Mirrors DTOs/TicketHistoryDto.cs: one line in the history of a case.
export type TicketHistoryItem = {
  id: number
  action: string
  // UTC, without a time zone suffix. Read it with parseApiDate.
  timestamp: string
  userId: string
  userName: string
}
