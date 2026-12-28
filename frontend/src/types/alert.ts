import type { AlertSla } from './sla'

export type AlertSeverity = 'Critical' | 'High' | 'Medium' | 'Low'

export type AlertStatus = 'New' | 'In triage' | 'Promoted' | 'Linked' | 'FalsePositive'

export type Alert = {
  canModify: boolean
  id: number
  title: string
  source: string
  severity: AlertSeverity
  status: AlertStatus
  timestamp: string
  closedAt: string | null
  sla: AlertSla | null
  customerId: number
  customerName: string
  ticketId: number | null
  score: number
  sourceDetail: string
  description: string | null
  assignedUserId: string | null
  assignedUserName: string | null
}

export type AlertPage = {
  items: Alert[]
  totalCount: number
  page: number
  pageSize: number
}

export type AlertFilters = {
  customerId: string
  severity: string
  source: string
  status: string
  from: string
  to: string
  search: string
  sort: string
  page: number
}
