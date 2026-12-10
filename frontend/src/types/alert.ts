export type AlertSeverity = 'Critical' | 'High' | 'Medium' | 'Low'

export type AlertStatus = 'New' | 'In triage' | 'Promoted' | 'Linked' | 'FalsePositive'

export type Alert = {
  id: number
  title: string
  source: string
  severity: AlertSeverity
  status: AlertStatus
  timestamp: string
  customerId: number
  customerName: string
  ticketId: number | null
  score: number
  sourceDetail: string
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
  search: string
  sort: string
  page: number
}
