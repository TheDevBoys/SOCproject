// Mirrors the SLA DTOs of the backend (DTOs/TicketSlaDto.cs and DTOs/CustomerSlaSettingsDto.cs).

export type Priority = 'Low' | 'Medium' | 'High' | 'Critical'

// TwentyFourSeven: the timer always runs. BusinessHours: only during the customer's business hours.
export type SlaClock = 'TwentyFourSeven' | 'BusinessHours'

export type SlaStatus = 'OnTrack' | 'AtRisk' | 'Breached' | 'Paused' | 'Met'

export type DayOfWeek = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday'

export type SlaTimer = {
  targetMinutes: number
  elapsedMinutes: number
  // Negative when the SLA is breached.
  remainingMinutes: number
  // UTC. null when the timer is paused or stopped.
  deadline: string | null
  status: SlaStatus
  isRunning: boolean
  stoppedAt: string | null
}

export type TicketSla = {
  priority: Priority
  clock: SlaClock
  warningThresholdPercent: number
  // The response timer's status until someone opens the ticket, then the resolution timer's.
  status: SlaStatus
  response: SlaTimer
  resolution: SlaTimer
}

export type AlertSla = Omit<TicketSla, 'status' | 'resolution'>

export type SlaTarget = {
  priority: Priority
  responseMinutes: number
  resolutionMinutes: number
  clock: SlaClock
  normPercent: number
}

export type CustomerSlaSettings = {
  customerId: number
  // true: the customer uses the standard SLA.
  isDefault: boolean
  businessDays: DayOfWeek[]
  // "08:00:00"
  businessHoursStart: string
  businessHoursEnd: string
  warningThresholdPercent: number
  targets: SlaTarget[]
}

export type UpdateCustomerSlaSettings = Omit<CustomerSlaSettings, 'customerId' | 'isDefault'>
