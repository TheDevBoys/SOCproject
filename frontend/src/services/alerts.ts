import { apiFetch } from './api'
import type { Alert } from '../types/alert'

// All alerts the user may see (the backend filters on customer access).
export function getAlerts() {
  return apiFetch<Alert[]>('/alerts')
}

// The alerts linked to one case. The backend has no filter for this yet, so we filter here.
export async function getAlertsForTicket(ticketId: number) {
  const alerts = await getAlerts()
  return alerts.filter(alert => alert.ticketId === ticketId)
}