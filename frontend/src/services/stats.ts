import { apiFetch } from './api'
import type { AlertStats, Report } from '../types/stats'

export function getAlertStats() {
  return apiFetch<AlertStats>('/stats/alerts')
}

// customerId undefined = all customers the user has access to.
export function getReport(days: number, customerId?: number) {
  const query = new URLSearchParams({ days: String(days) })
  if (customerId !== undefined) query.set('customerId', String(customerId))
  return apiFetch<Report>(`/stats/report?${query.toString()}`)
}
