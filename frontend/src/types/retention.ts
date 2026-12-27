// Mirrors the DTOs of RetentionController. Times are UTC without a time zone suffix.

export type ExpiryAction = 'Delete' | 'DeleteWithCase' | 'Archive' | 'Keep'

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
  unknownClosureDate: number
  lookAheadDays: number
  categories: RetentionCategoryCount[]
  missingPolicies: string[]
}

export type RetentionCategoryCount = {
  dataType: string
  expiredNow: number
  expiringSoon: number
  unknownClosureDate: number
  skippedLegalHold: number
}

export type RetentionStatus = {
  automaticCleanupEnabled: boolean
  intervalMinutes: number
  batchSize: number
  lastCleanupAt: string | null
  lastCleanupDetails: string | null
  lastCleanupSucceeded: boolean | null
}

export type LegalHold = {
  ticketId: number
  title: string
  customerName: string
  reason: string
  since: string
  canModify: boolean
}
