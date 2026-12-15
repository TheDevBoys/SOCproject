import { apiFetch } from './api'
import type { GrantedAccessLevel, OpenAccessRequest } from '../types/customerAccess'

// Open requests, oldest first.
export function getAccessRequests() {
  return apiFetch<OpenAccessRequest[]>('/access-requests')
}

// Approving gives the employee access to the customer (until the requested duration ends).
export function approveAccessRequest(id: number, accessLevel: GrantedAccessLevel = 'ReadOnly') {
  return apiFetch<null>(`/access-requests/${id}/approve`, { method: 'POST', body: { accessLevel } })
}

export function rejectAccessRequest(id: number) {
  return apiFetch<null>(`/access-requests/${id}/reject`, { method: 'POST' })
}
