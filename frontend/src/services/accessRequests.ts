import { apiFetch } from './api'
import type { OpenAccessRequest } from '../types/customerAccess'

// Open requests, oldest first.
export function getAccessRequests() {
  return apiFetch<OpenAccessRequest[]>('/access-requests')
}

// Approving gives the employee access to the customer (until the requested duration ends).
export function approveAccessRequest(id: number) {
  return apiFetch<null>(`/access-requests/${id}/approve`, { method: 'POST' })
}

export function rejectAccessRequest(id: number) {
  return apiFetch<null>(`/access-requests/${id}/reject`, { method: 'POST' })
}
