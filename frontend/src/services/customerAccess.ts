import { apiFetch } from './api'
import type { CustomerAccessGrant, GrantedAccessLevel } from '../types/customerAccess'

export function getCustomerAccess(userId: string): Promise<CustomerAccessGrant[]> {
  return apiFetch<CustomerAccessGrant[]>(`/users/${userId}/customers`)
}

export async function grantAccess(userId: string, customerId: number, accessLevel: GrantedAccessLevel = 'ReadOnly'): Promise<void> {
  await apiFetch<null>(`/users/${userId}/customers`, {
    method: 'POST',
    body: { customerId, accessLevel },
  })
}

export async function revokeAccess(userId: string, customerId: number): Promise<void> {
  await apiFetch<null>(`/users/${userId}/customers/${customerId}`, {
    method: 'DELETE',
  })
}