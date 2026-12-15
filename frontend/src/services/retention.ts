import { apiFetch } from './api'
import type { LegalHold, RetentionDryRun, RetentionPolicy, RetentionStatus } from '../types/retention'

export function getRetentionPolicies() {
  return apiFetch<RetentionPolicy[]>('/retention/policies')
}

// Counts what the deletion run would remove, without deleting anything.
export function runRetentionDryRun() {
  return apiFetch<RetentionDryRun>('/retention/dry-run')
}

export function getLegalHolds() {
  return apiFetch<LegalHold[]>('/retention/legal-holds')
}

export function setLegalHold(ticketId: number, reason: string) {
  return apiFetch<LegalHold>('/retention/legal-holds', { method: 'POST', body: { ticketId, reason } })
}

export function liftLegalHold(ticketId: number) {
  return apiFetch<null>(`/retention/legal-holds/${ticketId}`, { method: 'DELETE' })
}

export function getRetentionStatus() {
  return apiFetch<RetentionStatus>('/retention/status')
}
