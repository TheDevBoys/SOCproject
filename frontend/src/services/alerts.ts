import { apiFetch } from './api'
import type { Alert, AlertFilters, AlertPage } from '../types/alert'

export async function getAlerts(filters: AlertFilters): Promise<AlertPage> {
  const params = new URLSearchParams()

  Object.entries(filters).forEach(([key, value]) => {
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

async function changeAlert(path: string, method: 'POST' | 'PATCH', body?: object): Promise<Alert> {
  const response = await fetch(`/api/alerts/${path}`, {
    method,
    credentials: 'include',
    headers: body ? { 'Content-Type': 'application/json' } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  })

  if (!response.ok) {
    const message = response.status === 409 ? await response.text() : ''
    throw new Error(message || `Could not update alert (${response.status}).`)
  }

  return response.json()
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
export async function getAlertsForTicket(ticketId: number): Promise<Alert[]> {
  const page = await apiFetch<AlertPage>(`/alerts?ticketId=${ticketId}&pageSize=50`)
  return page.items
}
