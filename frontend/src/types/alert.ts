import type { Severity } from './ticket'

// Mirrors DTOs/AlertDto.cs.
export type Alert = {
  id: number
  title: string
  // Where the alert comes from, for example "EDR" or "Firewall".
  source: string
  severity: Severity
  status: string
  // UTC, without a time zone suffix. Read it with parseApiDate.
  timestamp: string
  customerId: number
  customerName: string
  // The case this alert is linked to. null when it is not linked yet.
  ticketId: number | null
  score: number
  sourceDetail: string
  assignedUserId: string | null
  assignedUserName: string | null
}