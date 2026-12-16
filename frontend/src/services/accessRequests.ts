import { apiFetch } from './api'
import type { CustomerSummary } from '../types/customer'
import type { GrantedAccessLevel, MyCustomerAccess, NewAccessRequest, OpenAccessRequest } from '../types/customerAccess'

// The latest requests of the signed-in employee, newest first.
export function getMyAccessRequests() {
  return apiFetch<OpenAccessRequest[]>('/access-requests/mine')
}

// Customers the signed-in employee can open right now, with level and end date.
export function getMyCustomers() {
  return apiFetch<MyCustomerAccess[]>('/access-requests/my-customers')
}

// Customers the signed-in employee can request: id and company name only.
export function getRequestableCustomers() {
  return apiFetch<CustomerSummary[]>('/access-requests/customers')
}

export function createAccessRequest(request: NewAccessRequest) {
  return apiFetch<OpenAccessRequest>('/access-requests', { method: 'POST', body: request })
}

// Open requests of all employees, oldest first. Superusers only.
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
