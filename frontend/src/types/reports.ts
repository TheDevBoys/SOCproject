import type { Severity } from './ticket'

export type ReportPeriod = 7 | 30 | 90

export type ReportFilter = {
  period: ReportPeriod
  customerId: number | null
}

export type ReportCustomer = {
  id: number
  name: string
}

export type ReportCustomerCount = {
  customerId: number
  customerName: string
  count: number
}

export type ReportSeverityCount = {
  severity: Severity
  count: number
}

export type ReportDailyCount = {
  date: string
  count: number
}

export type AlertSourceCount = {
  source: string
  count: number
}

export type CaseTierCount = {
  tier: number
  count: number
}

export type AlertStatistics = {
  total: number
  perDay: ReportDailyCount[]
  perCustomer: ReportCustomerCount[]
  perSeverity: ReportSeverityCount[]
  perSource: AlertSourceCount[]
  currentFalsePositives: number
  currentFalsePositivePercentage: number | null
  currentPromotedToCase: number
  currentLinkedToExistingCase: number
}

export type CaseStatistics = {
  created: number
  currentlyOpen: number
  currentlyClosed: number
  perCustomer: ReportCustomerCount[]
  perSeverity: ReportSeverityCount[]
  perTier: CaseTierCount[]
  escalationsToTier2: number
  escalationsToTier3: number
}

export type SlaCustomerStatistics = {
  customerId: number
  customerName: string
  cases: number
  metWithinTarget: number
  compliancePercentage: number | null
  averageResolutionMinutes: number | null
}

export type SlaStatistics = {
  available: boolean
  unavailableReason: string | null
  compliancePercentage: number | null
  averageFirstResponseMinutes: number | null
  averageResolutionMinutes: number | null
  breached: number | null
  metWithinTarget: number | null
  perCustomer: SlaCustomerStatistics[]
}

export type Report = {
  period: ReportPeriod
  from: string
  to: string
  generatedAt: string
  customerId: number | null
  customers: ReportCustomer[]
  alerts: AlertStatistics
  cases: CaseStatistics
  sla: SlaStatistics
}
