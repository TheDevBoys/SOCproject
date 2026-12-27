import { apiFetch } from './api'
import type { Observable } from '../types/caseWork'
import { endOfDay, startOfDay } from '../utils/dates'
import type { Alert, AlertFilters, AlertPage } from '../types/alert'

export async function getAlerts(filters: AlertFilters): Promise<AlertPage> {
  const params = new URLSearchParams()
  const query = {
    ...filters,
    from: filters.from && startOfDay(filters.from),
    to: filters.to && endOfDay(filters.to),
  }

  Object.entries(query).forEach(([key, value]) => {
    if (value !== '' && value !== 'all') {
      params.set(key, String(value))
    }
  })

  const response = await fetch(`/api/alerts?${params.toString()}`, {
    credentials: 'include',
  })

  if (!response.ok) {
    throw new Error(`Failed to fetch alerts: ${response.status} ${response.statusText}`)
  }

  return response.json()
}

export function getAlertObservables(id: number) {
  return apiFetch<Observable[]>(`/alerts/${id}/observables`)
}

export function getAlertSources() {
  return apiFetch<string[]>('/alerts/sources')
}

export function getAlert(id: number) {
  return apiFetch<Alert>(`/alerts/${id}`)
}

function changeAlert(path: string, method: 'POST' | 'PATCH', body?: object): Promise<Alert> {
  return apiFetch<Alert>(`/alerts/${path}`, { method, body })
}

export function assignAlert(id: number, assignedUserId: string | null) {
  return changeAlert(`${id}/assign`, 'PATCH', { assignedUserId })
}

export function promoteAlert(id: number) {
  return changeAlert(`${id}/promote`, 'POST')
}

export function linkAlert(id: number, ticketId: number) {
  return changeAlert(`${id}/link`, 'PATCH', { ticketId })
}

export function closeAlertAsFalsePositive(id: number) {
  return changeAlert(`${id}/false-positive`, 'PATCH')
}

// The alerts linked to one case, for the case detail page.
export function getAlertsForTicket(ticketId: number, page: number) {
  return apiFetch<AlertPage>(`/alerts?ticketId=${ticketId}&page=${page}`)
}
