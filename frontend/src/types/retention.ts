// Mirrors the DTOs of RetentionController. Times are UTC without a time zone suffix.

export type ExpiryAction = 'Delete' | 'DeleteWithCase' | 'Archive'

export type RetentionPolicy = {
  id: number
  dataType: string
  // Number of days, or null when the period is described in retentionNote.
  retentionPeriodInDays: number | null
  retentionNote: string | null
  countedFrom: string
  canOverride: boolean
  whenExpired: ExpiryAction
}

export type RetentionDryRun = {
  checkedAt: string
  expiredNow: number
  label30Within7Days: number
  label90Within7Days: number
  skippedLegalHold: number
}

export type LegalHold = {
  ticketId: number
  title: string
  customerName: string
  reason: string
  since: string
}
