import { apiFetch } from './api'
import type { UserSession } from '../types/session'

export function getSessions() {
  return apiFetch<UserSession[]>('/auth/sessions')
}

export function revokeSession(id: string) {
  return apiFetch<void>(`/auth/sessions/${encodeURIComponent(id)}`, { method: 'DELETE' })
}

export function revokeOtherSessions() {
  return apiFetch<void>('/auth/sessions/others', { method: 'DELETE' })
}
