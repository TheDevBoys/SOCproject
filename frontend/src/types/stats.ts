// Mirrors DTOs/AlertStatsDto.cs and DTOs/ReportDto.cs.

export type AlertStats = {
  openCount: number
  receivedLastHour: number
  // 24 numbers: the oldest hour first, the current hour last.
  perHour: number[]
  openBySource: { source: string; count: number }[]
}

export type CustomerSlaRow = {
  customerId: number
  customerName: string
  casesResolved: number
  withinSla: number
  compliancePercent: number
  avgResolutionMinutes: number
}

export type Report = {
  days: number
  // First day of the period (UTC). alertsPerDay starts on this day.
  from: string
  customerCount: number
  casesResolved: number
  resolvedWithinSla: number
  slaCompliancePercent: number | null
  avgFirstResponseMinutes: number | null
  avgCriticalResolutionMinutes: number | null
  alertsReceived: number
  alertsFalsePositive: number
  casesCreated: number
  escalatedToTier2: number
  escalatedToTier3: number
  alertsPerDay: number[]
  perCustomer: CustomerSlaRow[]
}
