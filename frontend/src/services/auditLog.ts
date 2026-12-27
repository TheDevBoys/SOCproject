import { apiFetch } from './api'
import { endOfDay, startOfDay } from '../utils/dates'
import type { AuditLogActor, AuditLogFilters, AuditLogPage } from '../types/auditLog'

// Turns the filters into a query string, leaving out the empty ones.
function toQuery(filters: AuditLogFilters) {
  const params = new URLSearchParams()
  if (filters.search.trim() !== '') params.set('search', filters.search.trim())
  if (filters.hours > 0) params.set('hours', String(filters.hours))
  if (filters.from !== '') params.set('from', startOfDay(filters.from))
  if (filters.to !== '') params.set('to', endOfDay(filters.to))
  if (filters.actorId !== '') params.set('actorId', filters.actorId)
  if (filters.customerId !== '') params.set('customerId', filters.customerId)
  if (filters.category !== '') params.set('category', filters.category)
  if (filters.result !== '') params.set('result', filters.result)
  params.set('page', String(filters.page))
  return params.toString()
}

export function getAuditLog(filters: AuditLogFilters) {
  return apiFetch<AuditLogPage>(`/audit-log?${toQuery(filters)}`)
}

export function getAuditLogActors() {
  return apiFetch<AuditLogActor[]>('/audit-log/users')
}

// The browser downloads the CSV from this address. The export itself is written to the audit log.
export function auditLogExportUrl(filters: AuditLogFilters) {
  return `/api/audit-log/export?${toQuery(filters)}`
}
